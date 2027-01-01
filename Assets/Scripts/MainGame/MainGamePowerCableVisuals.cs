using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Cosmetic only (Brian t110s634): a thin ground cable with anchor stakes, plus one spool at the crew's laying end.
    /// Replaces the old per-tile pole, crossbar and drum. Gameplay, selection and demolish stay on the Power Cable
    /// buildings (their box collider is left in place; the old mesh is only hidden).
    /// </summary>
    public static class MainGamePowerCableVisuals
    {
        // Brian t419u: the whole AP-to-Kilopower run must read from the strategy camera. A thicker high-vis jacket
        // that rides a little higher, so the terrain mesh never swallows a stretch of it.
        // Item 50 (Brian t750u: "The wiring too is very messy. They dont have to stick out. They can just be black."):
        // thin, low-profile matte-black cord that lies on the drawn ground, routed along right-angle grid lanes, no stakes.
        const float CableRadius = 0.032f;     // ~6 cm cord, low profile
        const float CableHover = 0.035f;      // just enough to stay out of the dirt
        const float OutpostCableHover = 0.09f; // Fix #4: outpost cords ride ~9 cm over the bare terrain
        const bool DrawStakes = false;        // steel stakes made the base look cluttered
        const float OrthoMinLeg = 0.35f;      // runs shorter than this on one axis stay straight (no tiny jog)
        const float SampleStep = 0.4f;
        const float StakeEvery = 2.8f;
        const int TubeSides = 8;
        const float BuildingAttach = 1.15f;
        const float ShipAttach = 5.5f;

        static GameObject root;
        static GameObject spoolGo;
        // Brian t419u: visible cable laying. The stretch the crew is laying this week unrolls from the spool as the
        // work hours pass (visual only; the sim still lays the tiles at End Week), and the rest of the route shows
        // as a faint dashed guide so the player sees where the line is going.
        static GameObject growGo, guideGo;
        static Mesh growMesh;
        static readonly List<int> routeBuf = new();
        static readonly List<Vector3> growPath = new();
        static readonly List<Vector3> guidePath = new();
        static int growLaid = -1, growTarget = -1, growCount = -1;
        static float growShown = -1f;
        static Vector3 growTip, growAhead;
        static bool haveGrowTip;
        static Material guideMat;
        /// <summary>Metres-ish ahead of the cable end where a crew member pulls the next length to.</summary>
        const float PullAhead = 1.8f;
        public static int LastHideCount;
        static Material cableMat, steelMat, spoolCableMat;
        static Mesh spoolMesh;

        public static void Refresh(MainGameController ctrl)
        {
            HideLegacyMeshes();
            if (ctrl == null || ctrl.Colony == null || !MainGameController.IsActive)
            {
                Clear();
                return;
            }
            BuildLines(ctrl);
            UpdateSpool(ctrl);
            lastTopology = TopologySignature(ctrl);
            topologyCtrl = ctrl;
        }

        // HGW-174: the cords were rebuilt only on load, cable laying, cable job changes, demolish and Disconnect.
        // A building that finished beside an existing cable, a cable or building broken by a hazard (and its repair),
        // a flood, or Longer Power Reach finishing changed which links exist, but the drawn cords stayed as they were.
        // Tick now notices any such change and redraws, so the cords on screen match the links the grid uses.
        static long lastTopology = long.MinValue;
        static MainGameController topologyCtrl;
        static float nextTopologyCheck;

        static long TopologySignature(MainGameController ctrl)
        {
            var col = ctrl.Colony;
            unchecked
            {
                long h = 1469598103934665603L;
                foreach (var t in col.Board.Tiles)
                {
                    if (t.Building == MainGameBuildingId.None) continue;
                    h = (h ^ t.Index) * 1099511628211L;
                    h = (h ^ (int)t.Building) * 1099511628211L;
                    h = (h ^ (t.Broken ? 1 : 0)) * 1099511628211L;
                }
                foreach (var st in col.Board.Sites) h = (h ^ (st.Tile + 7919)) * 1099511628211L;
                h = (h ^ col.Board.Tiles.Count) * 1099511628211L;
                h = (h ^ (col.CableJobActive ? col.CableJobTarget + 100003 : 17)) * 1099511628211L;
                h = (h ^ Reach(col)) * 1099511628211L;
                h = (h ^ (col.PowerUnplugVersion + 61)) * 1099511628211L; // HGW-180: unplugged buildings drop their cord
                // Finished building models: a model that appears or finishes changes where the cord plugs in.
                int models = 0;
                foreach (var b in BaseBuilding.ActiveBuildings)
                    if (b != null && b.Progress.State == BuildingProgress.BuildingState.Completed) models++;
                h = (h ^ models) * 1099511628211L;
                return h;
            }
        }

        static void SyncTopology(MainGameController ctrl)
        {
            if (ctrl == null || ctrl.Colony == null || !MainGameController.IsActive) return;
            if (Time.unscaledTime < nextTopologyCheck && topologyCtrl == ctrl) return;
            nextTopologyCheck = Time.unscaledTime + 0.25f;
            long sig = TopologySignature(ctrl);
            if (topologyCtrl == ctrl && sig == lastTopology) return;
            Refresh(ctrl);
        }

        public static void Clear()
        {
            ClearGrowth();
            if (root != null) Object.Destroy(root);
            root = null;
            if (spoolGo != null) Object.Destroy(spoolGo);
            spoolGo = null;
        }

        /// <summary>Turn off the old pole/drum mesh, keep colliders and the selection ring.</summary>
        static Mesh emptyMesh;

        static Mesh EmptyMesh()
        {
            if (emptyMesh == null)
            {
                emptyMesh = new Mesh { name = "HiddenPowerCable" };
                emptyMesh.vertices = new Vector3[0];
                emptyMesh.triangles = new int[0];
            }
            return emptyMesh;
        }

        static bool IsKeptVisual(string n)
        {
            if (string.IsNullOrEmpty(n)) return false;
            if (n.IndexOf("Selection", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (n.IndexOf("Indicator", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        public static void HideLegacyMesh(GameObject go)
        {
            if (go == null) return;
            if (go.GetComponent<MainGamePowerCableLegacyHide>() == null)
                go.AddComponent<MainGamePowerCableLegacyHide>();
            LastHideCount++;
            // The box collider lives on the root, so selection and demolish stay the same.
            // Hide every child visual (old pole, drum, "POWER CABLE" name) except the selection ring.
            var rootT = go.transform;
            for (int i = 0; i < rootT.childCount; i++)
            {
                var child = rootT.GetChild(i);
                if (child == null) continue;
                string n = child.name ?? "";
                if (IsKeptVisual(n)) continue;
                if (n.IndexOf("Vision", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (child.gameObject.activeSelf) child.gameObject.SetActive(false);
            }
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.gameObject == go || IsKeptVisual(mf.gameObject.name)) continue;
                mf.sharedMesh = EmptyMesh();
            }
        }

        static void HideLegacyMeshes()
        {
            foreach (var b in BaseBuilding.ActiveBuildings)
            {
                if (b == null || !IsPowerCableBuilding(b)) continue;
                HideLegacyMesh(b.gameObject);
            }
        }

        public static bool IsPowerCableBuilding(BaseBuilding b)
        {
            if (b == null) return false;
            string n = b.ResolvedBuildingSO != null ? b.ResolvedBuildingSO.Name : b.name;
            return !string.IsNullOrEmpty(n)
                && n.IndexOf("Power Cable", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // ── Network ─────────────────────────────────────────────────────────

        static Vector3 TileWorld(MainGameController ctrl, int tile)
        {
            return ctrl.TryGetCell(tile, out var cell)
                ? ColonyTileGrid.CellToWorldOnGround(cell)
                : Vector3.zero;
        }

        /// <summary>
        /// Terrain height only (planet collider / height field). Never a building roof, ship hull, or pivot.
        /// Floating cords (Brian t740u): this used to take the HIGHER of the coarse PlanetCollision collider and the drawn
        /// ground. That collider is a stride-4 copy of the terrain, so its flat triangles bridge across dips and hollows and
        /// sit above the ground you see there, which lifted the cable into the air over those spots. Use the drawn surface
        /// (the same ColonyTileGrid.SampleGroundY buildings, crew and survey teams stand on) and fall back to the collider
        /// only when there is no drawn ground.
        /// </summary>
        static float TerrainY(Vector3 p)
        {
            // Fix #4 (2026-12-19): at an outpost the Starship is hidden, but its berm landing pad can still be registered,
            // and ColonyTileGrid.SampleGroundY lifts anything on that invisible pad to the pad height. That raised the
            // greenhouse-to-Command-Post cord into the air. Use the bare terrain there, and on the outpost hub itself sit
            // on the hub base (never below it).
            if (MainGameOutpostHub.IsOutpost)
            {
                float bare = ColonyTileGrid.SampleTerrainY(p);
                if (MainGameOutpostHub.TryGetHubFootprint(out Vector3 hc, out float hubY, out float hubR))
                {
                    float hx = p.x - hc.x, hz = p.z - hc.z;
                    if (hx * hx + hz * hz <= hubR * hubR) bare = Mathf.Max(bare, hubY);
                }
                if (!float.IsNaN(bare) && !float.IsInfinity(bare)) return bare;
            }
            float drawn = ColonyTileGrid.SampleGroundY(p);
            if (!float.IsNaN(drawn) && !float.IsInfinity(drawn)) return drawn;
            var pg = PlanetGenerator.Instance;
            if (pg != null)
            {
                var child = pg.transform.Find("PlanetCollision");
                if (child != null && child.TryGetComponent<MeshCollider>(out var col)
                    && col.sharedMesh != null && col.enabled)
                {
                    Bounds b = col.bounds;
                    var ray = new Ray(new Vector3(p.x, b.max.y + 25f, p.z), Vector3.down);
                    // Brian t478u: the collision mesh sits up to ~1.2 units under the drawn ground, which buried the cable,
                    // the spool and the route guide. Use the drawn surface (what buildings and crew stand on) when higher.
                    if (col.Raycast(ray, out RaycastHit hit, b.size.y + 50f))
                        return hit.point.y;
                }
            }
            return drawn;
        }

        static float HoverNow => MainGameOutpostHub.IsOutpost ? OutpostCableHover : CableHover;

        static Vector3 OnGround(Vector3 p)
        {
            // Fix #4: a little more clearance on the new rocky outpost relief so ridges never swallow the cord.
            p.y = TerrainY(p) + (MainGameOutpostHub.IsOutpost ? OutpostCableHover : CableHover);
            return p;
        }

        static int Reach(MainGameColony col) =>
            col.Research != null && col.Research.IsUnlocked(MainGameResearchId.LongerPowerReach) ? 3 : 2;

        static void BuildLines(MainGameController ctrl)
        {
            var col = ctrl.Colony;
            var cables = new List<int>();
            var terminals = new List<int>();
            foreach (var t in col.Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || t.Broken) continue;
                if (t.Building == MainGameBuildingId.PowerCable) cables.Add(t.Index);
                else if (MainGameColony.IsPowerEndpointId(t.Building)) terminals.Add(t.Index);
            }

            if (root != null) Object.Destroy(root);
            root = new GameObject("Power Cable Ground Lines");

            // kW grid (2026-12-16): draw exactly the links the colony powers through (MainGameColony.PowerLinked): cable to
            // cable or endpoint. A generator beside a building is not joined until cabled (Brian t737u). What you see is what is connected.
            var nodes = new List<int>(cables.Count + terminals.Count);
            nodes.AddRange(cables);
            var isCable = new HashSet<int>(cables);
            var edges = new List<(int a, int b, int d)>();
            for (int i = 0; i < cables.Count; i++)
                for (int j = i + 1; j < cables.Count; j++)
                    if (col.PowerLinked(cables[i], cables[j])) edges.Add((cables[i], cables[j], col.Dist(cables[i], cables[j])));
            for (int i = 0; i < terminals.Count; i++)
                for (int j = i + 1; j < terminals.Count; j++)
                {
                    int a = terminals[i], b = terminals[j];
                    if (!col.PowerLinked(a, b)) continue;
                    edges.Add((a, b, col.Dist(a, b)));
                    if (!nodes.Contains(a)) nodes.Add(a);
                    if (!nodes.Contains(b)) nodes.Add(b);
                }
            // Cable reach (Brian t256u): Connect Power only lays cable tiles where the line would otherwise break, so a
            // short run can be a single cable tile that sits within power reach of BOTH the source and the building.
            // Each cable therefore links to every power endpoint it reaches (sources: camp / generators; consumers),
            // not just its single nearest building, so the drawn cord runs all the way from source to building.
            // While a crew is still laying toward a building, that building is left unlinked so the cord grows as
            // tiles go down instead of jumping ahead to it.
            foreach (int c in cables)
            {
                foreach (int t in terminals)
                {
                    if (!col.PowerLinked(c, t)) continue;
                    edges.Add((c, t, col.Dist(c, t)));
                    if (!nodes.Contains(t)) nodes.Add(t);
                }
            }
            if (edges.Count == 0) return;
            // HGW-423: draw along the actual laid cable tiles and power endpoints (Kruskal spanning forest on real
            // PowerLinked edges, prioritizing cable-to-cable links first so cords visibly follow laid cable routes
            // and only connect real power endpoints).
            var nodePos = new Dictionary<int, Vector3>(nodes.Count);
            foreach (int n in nodes) nodePos[n] = TileWorld(ctrl, n);
            float WorldDistSq(int u, int v)
            {
                Vector3 a = nodePos[u], b = nodePos[v];
                float dx = a.x - b.x, dz = a.z - b.z;
                return dx * dx + dz * dz;
            }
            edges.Sort((x, y) =>
            {
                int px = (isCable.Contains(x.a) && isCable.Contains(x.b)) ? 0 : 1;
                int py = (isCable.Contains(y.a) && isCable.Contains(y.b)) ? 0 : 1;
                if (px != py) return px.CompareTo(py);
                return WorldDistSq(x.a, x.b).CompareTo(WorldDistSq(y.a, y.b));
            });

            var parent = new Dictionary<int, int>(nodes.Count);
            foreach (int n in nodes) parent[n] = n;
            int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }

            var tube = new List<Vector3>();
            var tubeTris = new List<int>();
            var tubeNorm = new List<Vector3>();
            var stakeV = new List<Vector3>();
            var stakeT = new List<int>();
            var stakeN = new List<Vector3>();
            var pathBuf = new List<Vector3>(16);
            var drawEdges = new List<(int a, int b)>();

            foreach (var e in edges)
            {
                int ra = Find(e.a), rb = Find(e.b);
                if (ra == rb) continue;
                parent[rb] = ra;
                drawEdges.Add((e.a, e.b));
            }

            foreach (var (u, v) in drawEdges)
            {
                Vector3 a = Attach(ctrl, col, u, v, isCable.Contains(u));
                Vector3 b = Attach(ctrl, col, v, u, isCable.Contains(v));
                pathBuf.Clear();
                chainLegBuf.Clear();
                SampleAroundShip(a, b, chainLegBuf);
                if (chainLegBuf.Count > 2) SmoothCorners(chainLegBuf);
                pathBuf.AddRange(chainLegBuf);
                RemoveHairpins(pathBuf);
                FlattenPath(pathBuf);
                HugSurface(pathBuf);
                if (pathBuf.Count < 2) continue;
                AddTube(tube, tubeTris, tubeNorm, pathBuf, CableRadius, TubeSides);
                if (DrawStakes) AddStakes(stakeV, stakeT, stakeN, pathBuf);
            }

            if (tube.Count > 0)
                AddMeshChild(root.transform, "Cable", tube, tubeTris, tubeNorm, CableMat());
            if (stakeV.Count > 0)
                AddMeshChild(root.transform, "Stakes", stakeV, stakeT, stakeN, SteelMat());
        }

        /// <summary>A building the ground cable should visibly plug into: the camp, a generator, or a power consumer.</summary>
        static bool IsPowerEndpoint(MainGameColony col, int tile)
        {
            var b = col.Board.At(tile).Building;
            if (b == MainGameBuildingId.None || b == MainGameBuildingId.PowerCable) return false;
            if (b == MainGameBuildingId.CommandPost) return true;
            var info = MainGameData.Get(b);
            return info.PowerOutput > 0 || info.NeedsPower;
        }

        static Vector3 Attach(MainGameController ctrl, MainGameColony col, int tile, int from, bool isCable)
        {
            var p = OnGround(TileWorld(ctrl, tile));
            if (isCable) return p;
            var q = OnGround(TileWorld(ctrl, from));
            var flat = p - q; flat.y = 0f;
            if (col.Board.At(tile).Building == MainGameBuildingId.CommandPost)
            {
                // Fix #4: at an outpost, plug into the edge of the drawn hub (landing pad / Command Center) at its base.
                if (MainGameOutpostHub.IsOutpost)
                {
                    if (flat.magnitude < 0.1f) return p;
                    float hubR = MainGameOutpostHub.TryGetHubFootprint(out _, out _, out float hr) ? hr : 3.6f;
                    float stopAt = Mathf.Min(hubR + 0.1f, Mathf.Max(0f, flat.magnitude - 0.1f));
                    return OnGround(p - flat.normalized * stopAt);
                }
                // Walk toward the ship and stop just outside the hull, on the dirt.
                float len = flat.magnitude;
                if (len < 0.1f) return p;
                var dir = flat / len;
                Vector3 last = q;
                float max = col.HullBlocked != null ? len : Mathf.Min(len, Mathf.Max(0.5f, len - ShipAttach));
                var ship = SeatedShip(); // Brian t678u: stop at the real hull / crew lift too, not just at a hull tile
                for (float s = 0.1f; s < max; s += 0.1f)
                {
                    var probe = OnGround(q + dir * s);
                    if (ship != null && StarshipCommandPostMesh.InsideHullOrLift(ship, probe, ShipCableGap))
                        return last;
                    if (col.HullBlocked != null && ctrl.TryGetTileIndex(probe, out int idx) && col.HullBlocked(idx))
                        return last;
                    last = probe;
                }
                if (col.HullBlocked == null && len > ShipAttach)
                    return OnGround(p - dir * ShipAttach);
                return last;
            }

            // Meet the building at its footprint on the ground, never the roof or pivot.
            var bld = BuildingOnTile(ctrl, tile);
            if (bld != null && TrySocketAtFootprint(bld, q, out var socket))
                return socket;

            float stop = BuildingAttach;
            if (flat.magnitude <= stop + 0.05f) return q;
            return OnGround(p - flat.normalized * stop);
        }

        static BaseBuilding BuildingOnTile(MainGameController ctrl, int tile)
        {
            foreach (var b in BaseBuilding.ActiveBuildings)
            {
                if (b == null) continue;
                if (ctrl.TryGetTileIndex(b.transform.position, out int idx) && idx == tile)
                    return b;
            }
            return null;
        }

        static bool TrySocketAtFootprint(BaseBuilding bld, Vector3 from, out Vector3 socket)
        {
            socket = from;
            if (!TryGetFootprint(bld, out Bounds bounds)) return false;
            var center = new Vector3(bounds.center.x, 0f, bounds.center.z);
            var start = new Vector3(from.x, 0f, from.z);
            var dir = center - start; dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f)
            {
                socket = OnGround(from);
                return true;
            }
            dir.Normalize();
            float max = Vector3.Distance(start, center) + 0.5f;
            Vector3 last = OnGround(from);
            const float margin = 0.2f;
            for (float s = 0.1f; s <= max; s += 0.15f)
            {
                var xz = start + dir * s;
                if (InsideBoundsXZ(bounds, xz, -margin))
                {
                    socket = last;
                    return true;
                }
                last = OnGround(new Vector3(xz.x, 0f, xz.z));
            }
            socket = last;
            return true;
        }

        static bool TryGetFootprint(BaseBuilding bld, out Bounds bounds)
        {
            bounds = new Bounds();
            bool any = false;
            foreach (var r in bld.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled) continue;
                string n = r.gameObject.name ?? "";
                if (IsKeptVisual(n)) continue;
                if (n.IndexOf("Vision", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            if (any) return true;
            foreach (var c in bld.GetComponentsInChildren<Collider>())
            {
                if (c == null || !c.enabled || c.isTrigger) continue;
                string n = c.gameObject.name ?? "";
                if (n.IndexOf("Vision", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (!any) { bounds = c.bounds; any = true; }
                else bounds.Encapsulate(c.bounds);
            }
            return any;
        }

        static bool InsideBoundsXZ(Bounds bounds, Vector3 xz, float inset)
        {
            // Negative inset shrinks the box so the socket stops just outside the wall.
            return xz.x >= bounds.min.x - inset && xz.x <= bounds.max.x + inset
                && xz.z >= bounds.min.z - inset && xz.z <= bounds.max.z + inset;
        }

        static readonly List<Vector3> shipVia = new();
        static readonly List<Vector3> legBuf = new();
        // HGW-415: per-leg output for chained cable runs. Must NOT be legBuf: SampleAroundShip clears and refills legBuf
        // for each hull-detour leg, so passing legBuf as its output made it copy the list into itself forever (OOM on save load).
        static readonly List<Vector3> chainLegBuf = new();
        const float ShipCableGap = 0.2f; // world units the ground cable keeps off the hull / crew lift (Brian t678u)

        static Transform SeatedShip()
        {
            // Fix #4: an outpost has no Starship hull (it is hidden behind the landing pad / Command Center), so cords
            // must not bend round the invisible hull or stop at it. That detour drew the crazy zigzags from the Kilopower.
            if (MainGameOutpostHub.IsOutpost) return null;
            if (!StarshipCommandPostMesh.UseStarship) return null;
            var cp = StarshipCommandPostMesh.FindCommandPost();
            return cp != null && StarshipCommandPostMesh.HasSeatedShip(cp) ? cp : null;
        }

        /// <summary>Brian t678u (visual only): ground samples a to b, bent round the Starship when the straight run crosses it.</summary>
        static void SampleAroundShip(Vector3 a, Vector3 b, List<Vector3> pts)
        {
            shipVia.Clear();
            var cp = SeatedShip();
            if (cp != null) StarshipCommandPostMesh.RouteAroundHullAndLift(cp, a, b, shipVia, 0.45f, 0.1f);
            if (shipVia.Count == 0) { SampleOrthogonal(cp, a, b, pts); return; }
            Vector3 prev = a;
            for (int i = 0; i <= shipVia.Count; i++)
            {
                Vector3 next = i < shipVia.Count ? shipVia[i] : b;
                legBuf.Clear();
                SampleGround(prev, next, legBuf);
                for (int k = pts.Count > 0 ? 1 : 0; k < legBuf.Count; k++) pts.Add(legBuf[k]);
                prev = next;
            }
        }

        /// <summary>
        /// Item 50: lay the cord along a right-angle (L-shaped) grid lane instead of a diagonal: run along the longer axis,
        /// turn 90° once, finish on the other axis. If that elbow would cut through the Starship, try the other elbow,
        /// and fall back to the straight line only when both are blocked.
        /// </summary>
        static void SampleOrthogonal(Transform ship, Vector3 a, Vector3 b, List<Vector3> pts)
        {
            // HGW-413 Pass 3: run clean direct ground cables instead of per-tile 90-degree L-elbows that
            // produced jagged hairpin zig-zags across hex-grid runs. Hull detours are handled by SampleAroundShip.
            SampleGround(a, b, pts);
        }

        /// <summary>HGW-413 Pass 3: drop redundant intermediate cable tile centers that lie within a straight corridor or double back.</summary>
        static void SimplifyWaypoints(List<Vector3> pts)
        {
            if (pts.Count <= 2) return;
            for (int pass = 0; pass < 4 && pts.Count > 2; pass++)
            {
                bool removed = false;
                for (int i = 1; i < pts.Count - 1; i++)
                {
                    Vector3 a = pts[i - 1], m = pts[i], b = pts[i + 1];
                    Vector2 d1 = new Vector2(m.x - a.x, m.z - a.z);
                    Vector2 d2 = new Vector2(b.x - m.x, b.z - m.z);
                    float l1 = d1.magnitude, l2 = d2.magnitude;
                    if (l1 < 0.25f || l2 < 0.25f) { pts.RemoveAt(i--); removed = true; continue; }
                    float dot = Vector2.Dot(d1 / l1, d2 / l2);
                    // HGW-416: drop acute V-bends (dot < -0.15) and nearly-collinear intermediate cable hops (dot > 0.92)
                    if (dot < -0.15f || dot > 0.92f)
                    {
                        pts.RemoveAt(i--);
                        removed = true;
                    }
                }
                if (!removed) break;
            }
        }

        /// <summary>HGW-416: round interior corners with a gentle Chaikin fillet so ground cables never show sharp jagged elbows.</summary>
        static void SmoothCorners(List<Vector3> pts)
        {
            if (pts == null || pts.Count <= 2) return;
            for (int iter = 0; iter < 2; iter++)
            {
                var smoothed = new List<Vector3>(pts.Count * 2);
                smoothed.Add(pts[0]);
                for (int i = 1; i < pts.Count - 1; i++)
                {
                    Vector3 a = pts[i - 1], m = pts[i], b = pts[i + 1];
                    Vector3 d1 = a - m; d1.y = 0f;
                    Vector3 d2 = b - m; d2.y = 0f;
                    float l1 = d1.magnitude, l2 = d2.magnitude;
                    if (l1 < 0.25f || l2 < 0.25f) { smoothed.Add(m); continue; }
                    float cut = Mathf.Min(0.45f, Mathf.Min(l1, l2) * 0.28f);
                    smoothed.Add(OnGround(m + (d1 / l1) * cut));
                    smoothed.Add(OnGround(m + (d2 / l2) * cut));
                }
                smoothed.Add(pts[pts.Count - 1]);
                pts.Clear();
                pts.AddRange(smoothed);
            }
        }

        /// <summary>HGW-413 Pass 3: strip any sampled back-and-forth hairpin reversals along the final ground polyline.</summary>
        static void RemoveHairpins(List<Vector3> pts)
        {
            if (pts.Count <= 2) return;
            for (int pass = 0; pass < 4 && pts.Count > 2; pass++)
            {
                bool removed = false;
                for (int i = 1; i < pts.Count - 1; i++)
                {
                    Vector2 d1 = new Vector2(pts[i].x - pts[i - 1].x, pts[i].z - pts[i - 1].z);
                    Vector2 d2 = new Vector2(pts[i + 1].x - pts[i].x, pts[i + 1].z - pts[i].z);
                    float l1 = d1.magnitude, l2 = d2.magnitude;
                    if (l1 < 0.05f || l2 < 0.05f) { pts.RemoveAt(i--); removed = true; continue; }
                    if (Vector2.Dot(d1 / l1, d2 / l2) < -0.45f)
                    {
                        pts.RemoveAt(i--);
                        removed = true;
                    }
                }
                if (!removed) break;
            }
        }

        static bool ElbowHitsShip(Transform ship, Vector3 a, Vector3 corner, Vector3 b) =>
            LegHitsShip(ship, a, corner) || LegHitsShip(ship, corner, b);

        static bool LegHitsShip(Transform ship, Vector3 a, Vector3 b)
        {
            var d = b - a; d.y = 0f;
            float len = d.magnitude;
            for (float s = 0.25f; s < len - 0.25f; s += 0.4f)
                if (StarshipCommandPostMesh.InsideHullOrLift(ship, OnGround(a + d * (s / len)), ShipCableGap))
                    return true;
            return false;
        }

        static void SampleGround(Vector3 a, Vector3 b, List<Vector3> pts)
        {
            a = OnGround(a);
            b = OnGround(b);
            var d = b - a; d.y = 0f;
            float len = d.magnitude;
            int n = Mathf.Max(2, Mathf.CeilToInt(len / SampleStep) + 1);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1);
                var p = Vector3.Lerp(a, b, t);
                pts.Add(OnGround(p));
            }
        }

        /// <summary>Pull any point that jumped above the dirt (roof / pivot / bad sample) back onto the run.</summary>
        static void FlattenPath(List<Vector3> pts)
        {
            if (pts == null || pts.Count < 2) return;
            const float maxRise = 0.35f;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 1; i < pts.Count - 1; i++)
                {
                    float lo = Mathf.Min(pts[i - 1].y, pts[i + 1].y);
                    if (pts[i].y <= lo + maxRise) continue;
                    var p = pts[i];
                    p.y = (pts[i - 1].y + pts[i + 1].y) * 0.5f;
                    pts[i] = p;
                }
            }
            if (pts[0].y > pts[1].y + maxRise)
            {
                var p = pts[0];
                p.y = pts[1].y;
                pts[0] = p;
            }
            int last = pts.Count - 1;
            if (pts[last].y > pts[last - 1].y + maxRise)
            {
                var p = pts[last];
                p.y = pts[last - 1].y;
                pts[last] = p;
            }
        }

        /// <summary>
        /// Floating cords (Brian t740u): put every sample back on the drawn ground (CableHover above it), then subdivide any
        /// stretch where the straight tube between two samples leaves the ground: a bump rising into the tube, or a dip the
        /// tube bridges over. Each new mid-point sits on the ground, and each half is checked again.
        /// </summary>
        static void HugSurface(List<Vector3> pts)
        {
            if (pts == null || pts.Count < 2) return;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                p.y = TerrainY(p) + HoverNow;
                pts[i] = p;
            }
            const float tol = 0.03f;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                var a = pts[i];
                var b = pts[i + 1];
                var flat = b - a; flat.y = 0f;
                if (flat.magnitude < 0.12f) continue;
                var mid = Vector3.Lerp(a, b, 0.5f);
                float want = TerrainY(mid) + HoverNow;
                if (Mathf.Abs(mid.y - want) <= tol) continue;
                mid.y = want;
                pts.Insert(i + 1, mid);
                i--;
                if (pts.Count > 6000) break;
            }
        }

        static void AddTube(List<Vector3> v, List<int> t, List<Vector3> n, List<Vector3> path, float radius, int sides)
        {
            int start = v.Count;
            for (int i = 0; i < path.Count; i++)
            {
                var tangent = i < path.Count - 1 ? path[i + 1] - path[i]
                    : path[i] - path[i - 1];
                if (tangent.sqrMagnitude < 1e-8f) tangent = Vector3.forward;
                tangent.Normalize();
                // Floating cords (Brian t740u): keep the ring level across the cord. The old frame tilted the ring with the
                // slope, so on steep ground the tube's lower edge sank into the dirt and the terrain swallowed that stretch.
                var flatT = tangent; flatT.y = 0f;
                if (flatT.sqrMagnitude < 1e-6f) flatT = Vector3.forward;
                var binorm = Vector3.Cross(Vector3.up, flatT);
                binorm.Normalize();
                var norm = Vector3.Cross(tangent, binorm).normalized;
                for (int s = 0; s < sides; s++)
                {
                    float a = (Mathf.PI * 2f * s) / sides;
                    var off = (binorm * Mathf.Cos(a) + norm * Mathf.Sin(a)) * radius;
                    v.Add(path[i] + off);
                    n.Add(off.normalized);
                }
            }
            for (int i = 0; i < path.Count - 1; i++)
            {
                int a = start + i * sides;
                int b = a + sides;
                for (int s = 0; s < sides; s++)
                {
                    int s1 = (s + 1) % sides;
                    t.Add(a + s); t.Add(b + s); t.Add(a + s1);
                    t.Add(a + s1); t.Add(b + s); t.Add(b + s1);
                }
            }
        }

        static void AddStakes(List<Vector3> v, List<int> t, List<Vector3> n, List<Vector3> path)
        {
            float total = 0f;
            for (int i = 1; i < path.Count; i++)
                total += Vector3.Distance(path[i - 1], path[i]);
            if (total < 0.6f) return;
            float first = Mathf.Min(1.2f, total * 0.35f);
            for (float s = first; s < total - 0.5f; s += StakeEvery)
                AddStakeAt(v, t, n, PointAlong(path, s), TangentAlong(path, s));
        }

        static Vector3 PointAlong(List<Vector3> path, float dist)
        {
            float acc = 0f;
            for (int i = 1; i < path.Count; i++)
            {
                float d = Vector3.Distance(path[i - 1], path[i]);
                if (acc + d >= dist)
                    return Vector3.Lerp(path[i - 1], path[i], (dist - acc) / Mathf.Max(d, 1e-4f));
                acc += d;
            }
            return path[path.Count - 1];
        }

        static Vector3 TangentAlong(List<Vector3> path, float dist)
        {
            float acc = 0f;
            for (int i = 1; i < path.Count; i++)
            {
                var dlt = path[i] - path[i - 1];
                float d = dlt.magnitude;
                if (acc + d >= dist) return dlt.sqrMagnitude > 1e-8f ? dlt.normalized : Vector3.forward;
                acc += d;
            }
            return Vector3.forward;
        }

        static void AddStakeAt(List<Vector3> v, List<int> t, List<Vector3> n, Vector3 pos, Vector3 tangent)
        {
            tangent.y = 0f;
            if (tangent.sqrMagnitude < 1e-6f) tangent = Vector3.forward;
            tangent.Normalize();
            // Low steel peg, a bit taller and lighter so it reads on the dirt, clamp around the cable.
            float groundY = TerrainY(pos);
            var basePos = new Vector3(pos.x, groundY, pos.z);
            AddBox(v, t, n, basePos + Vector3.up * 0.11f, new Vector3(0.036f, 0.22f, 0.036f), Quaternion.identity);
            var clampPos = new Vector3(pos.x, pos.y, pos.z);
            var rot = Quaternion.LookRotation(tangent, Vector3.up);
            AddBox(v, t, n, clampPos, new Vector3(0.09f, 0.032f, 0.055f), rot);
        }

        static void AddBox(List<Vector3> v, List<int> t, List<Vector3> n, Vector3 center, Vector3 size, Quaternion rot)
        {
            var hx = rot * new Vector3(size.x * 0.5f, 0f, 0f);
            var hy = rot * new Vector3(0f, size.y * 0.5f, 0f);
            var hz = rot * new Vector3(0f, 0f, size.z * 0.5f);
            // 6 faces, 4 verts each
            AddFace(v, t, n, center + hy, hx, hz, rot * Vector3.up);
            AddFace(v, t, n, center - hy, hx, -hz, rot * Vector3.down);
            AddFace(v, t, n, center + hz, hx, -hy, rot * Vector3.forward);
            AddFace(v, t, n, center - hz, -hx, -hy, rot * Vector3.back);
            AddFace(v, t, n, center + hx, hz, -hy, rot * Vector3.right);
            AddFace(v, t, n, center - hx, -hz, -hy, rot * Vector3.left);
        }

        static void AddFace(List<Vector3> v, List<int> t, List<Vector3> n,
            Vector3 c, Vector3 u, Vector3 w, Vector3 normal)
        {
            int i = v.Count;
            v.Add(c - u - w); v.Add(c + u - w); v.Add(c + u + w); v.Add(c - u + w);
            n.Add(normal); n.Add(normal); n.Add(normal); n.Add(normal);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
            t.Add(i); t.Add(i + 2); t.Add(i + 3);
        }

        static void AddMeshChild(Transform parent, string name, List<Vector3> v, List<int> t, List<Vector3> n, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            mesh.SetNormals(n);
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }

        // ── Spool at the laying end ─────────────────────────────────────────

        static void UpdateSpool(MainGameController ctrl)
        {
            var col = ctrl.Colony;
            if (col == null || !col.TryGetCableLayingPoint(out int at, out int toward))
            {
                if (spoolGo != null) Object.Destroy(spoolGo);
                spoolGo = null;
                return;
            }
            var pos = TileWorld(ctrl, at);
            var aim = TileWorld(ctrl, toward) - pos;
            aim.y = 0f;
            if (aim.sqrMagnitude < 0.01f) aim = Vector3.forward;
            if (spoolGo == null)
            {
                spoolGo = new GameObject("Cable Laying Spool");
                spoolGo.AddComponent<MeshFilter>().sharedMesh = SpoolMesh();
                var r = spoolGo.AddComponent<MeshRenderer>();
                r.sharedMaterials = new[] { SteelMat(), SpoolCableMat() };
            }
            pos.y = TerrainY(pos);
            spoolGo.transform.position = pos;
            spoolGo.transform.rotation = Quaternion.LookRotation(aim.normalized, Vector3.up);
            if (haveGrowTip) PlaceSpoolAtTip();
        }

        // ── Visible laying (Brian t419u) ────────────────────────────────────

        // t461u: the whole run (source plug, route tiles, building plug) as one ground path. The spool tip is a point on
        // it that follows the colony's real-time job progress, so the yellow cable grows at the spool speed.
        static readonly List<Vector3> fullPath = new();
        static readonly List<float> fullCum = new();
        static readonly List<float> tileArc = new();
        static readonly List<Vector3> subBuf = new();
        static int fullKey;
        static float fullLen;

        /// <summary>Where the cable end is right now and a point a little further along the run (crew spots).</summary>
        public static bool TryGetCableWorkSpots(out Vector3 tip, out Vector3 ahead)
        {
            tip = growTip;
            ahead = growAhead;
            return haveGrowTip && growGo != null;
        }

        /// <summary>Each frame from MainGameController.LateUpdate: grow the cable to the job's real-time progress and keep the spool on its end.</summary>
        public static void Tick(MainGameController ctrl)
        {
            SyncTopology(ctrl);
            var col = ctrl != null ? ctrl.Colony : null;
            if (col == null || !MainGameController.IsActive || !col.CableJobActive
                || !col.TryGetCableRoute(routeBuf, out int laid) || routeBuf.Count == 0
                || !col.TryGetCableLay(out _, out float u))
            {
                ClearGrowth();
                return;
            }
            int target = col.CableJobTarget;
            int key = target * 397 ^ routeBuf.Count * 31 ^ routeBuf[0];
            if (growGo == null || key != fullKey)
            {
                fullKey = key;
                BuildFullPath(ctrl, col, target);
                growLaid = -1;
                growShown = -1f;
            }
            if (fullPath.Count < 2) return;

            float arcLaid = laid > 0 ? tileArc[Mathf.Min(laid, tileArc.Count) - 1] : 0f;
            float arcTip = Mathf.Max(ArcAt(u, routeBuf.Count), arcLaid);
            if (growMesh != null && laid == growLaid && Mathf.Abs(arcTip - growShown) < 0.02f) return;
            growLaid = laid;
            growShown = arcTip;

            growTip = PointAtArc(arcTip);
            float aheadArc = Mathf.Min(fullLen, arcTip + PullAhead);
            growAhead = PointAtArc(aheadArc);
            if ((growAhead - growTip).sqrMagnitude < 1e-4f)
                growAhead = growTip + (growTip - PointAtArc(Mathf.Max(0f, arcTip - PullAhead))).normalized * 0.5f;
            haveGrowTip = true;

            if (growGo == null)
            {
                growGo = new GameObject("Power Cable Being Laid");
                growMesh = new Mesh { name = "CableBeingLaid" };
                growGo.AddComponent<MeshFilter>().sharedMesh = growMesh;
                var r = growGo.AddComponent<MeshRenderer>();
                r.sharedMaterial = CableMat();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            var v = new List<Vector3>(); var t = new List<int>(); var n = new List<Vector3>();
            SubPath(arcLaid, arcTip, subBuf);
            if (arcTip - arcLaid > 0.03f && subBuf.Count >= 2) AddTube(v, t, n, subBuf, CableRadius, TubeSides);
            growMesh.Clear();
            growMesh.SetVertices(v);
            growMesh.SetTriangles(t, 0);
            growMesh.SetNormals(n);
            growMesh.RecalculateBounds();
            SubPath(arcTip, fullLen, subBuf);
            BuildGuide(subBuf);
            PlaceSpoolAtTip();
        }

        static void PlaceSpoolAtTip()
        {
            if (spoolGo == null || !haveGrowTip) return;
            var aim = growAhead - growTip;
            aim.y = 0f;
            if (aim.sqrMagnitude < 1e-4f) aim = spoolGo.transform.forward;
            var pos = growTip;
            pos.y = TerrainY(pos);
            spoolGo.transform.position = pos;
            spoolGo.transform.rotation = Quaternion.LookRotation(aim.normalized, Vector3.up);
        }

        static void BuildFullPath(MainGameController ctrl, MainGameColony col, int target)
        {
            fullPath.Clear();
            fullCum.Clear();
            tileArc.Clear();
            var pts = new List<Vector3>();
            var idx = new List<int>();
            int src = NearestSource(col, routeBuf[0]);
            if (src >= 0) { pts.Add(Attach(ctrl, col, src, routeBuf[0], false)); idx.Add(-1); }
            for (int i = 0; i < routeBuf.Count; i++) { pts.Add(OnGround(TileWorld(ctrl, routeBuf[i]))); idx.Add(i); tileArc.Add(0f); }
            if (target >= 0) { pts.Add(Attach(ctrl, col, target, routeBuf[routeBuf.Count - 1], false)); idx.Add(-1); }
            float acc = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                if (i == 0)
                {
                    fullPath.Add(pts[0]);
                    fullCum.Add(0f);
                }
                else
                {
                    var seg = new List<Vector3>();
                    SampleAroundShip(pts[i - 1], pts[i], seg);
                    FlattenPath(seg);
                    HugSurface(seg);
                    for (int k = 1; k < seg.Count; k++)
                    {
                        acc += Vector3.Distance(fullPath[fullPath.Count - 1], seg[k]);
                        fullPath.Add(seg[k]);
                        fullCum.Add(acc);
                    }
                }
                if (idx[i] >= 0) tileArc[idx[i]] = acc;
            }
            fullLen = acc;
        }

        /// <summary>Arc length along the run for a roll-out fraction. Tile k is down at u = (k+1)/n; the last tile goes down with the final hookup.</summary>
        static float ArcAt(float u, int n)
        {
            u = Mathf.Clamp01(u);
            if (u >= 1f) return fullLen;
            float x = u * n;
            int j = Mathf.Min((int)x, n - 1);
            float f = x - j;
            float a0 = j == 0 ? 0f : tileArc[j - 1];
            float a1 = j == n - 1 ? fullLen : tileArc[j];
            return Mathf.Lerp(a0, a1, f);
        }

        static Vector3 PointAtArc(float a)
        {
            if (fullPath.Count == 0) return Vector3.zero;
            a = Mathf.Clamp(a, 0f, fullLen);
            for (int i = 1; i < fullCum.Count; i++)
            {
                if (fullCum[i] < a) continue;
                float seg = fullCum[i] - fullCum[i - 1];
                return Vector3.Lerp(fullPath[i - 1], fullPath[i], seg > 1e-5f ? (a - fullCum[i - 1]) / seg : 0f);
            }
            return fullPath[fullPath.Count - 1];
        }

        static void SubPath(float a, float b, List<Vector3> into)
        {
            into.Clear();
            if (b < a) b = a;
            into.Add(PointAtArc(a));
            for (int i = 0; i < fullCum.Count; i++)
                if (fullCum[i] > a + 1e-4f && fullCum[i] < b - 1e-4f) into.Add(fullPath[i]);
            into.Add(PointAtArc(b));
        }

        /// <summary>Faint dashed guide from the cable end to the building (the part not rolled out yet).</summary>
        static void BuildGuide(List<Vector3> pts)
        {
            if (pts.Count < 2 || PathLength(pts) < 0.1f)
            {
                if (guideGo != null) guideGo.SetActive(false);
                return;
            }
            if (guideGo == null)
            {
                guideGo = new GameObject("Power Cable Route Guide");
                var lr = guideGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.widthMultiplier = 0.16f;
                lr.numCapVertices = 2;
                lr.textureMode = LineTextureMode.Tile;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.sharedMaterial = GuideMat();
                lr.startColor = lr.endColor = new Color(1f, 0.82f, 0.2f, 0.55f);
            }
            guideGo.SetActive(true);
            var line = guideGo.GetComponent<LineRenderer>();
            var lift = new Vector3[pts.Count];
            for (int i = 0; i < pts.Count; i++) lift[i] = pts[i] + Vector3.up * 0.06f;
            line.positionCount = lift.Length;
            line.SetPositions(lift);
            if (line.sharedMaterial != null) line.sharedMaterial.mainTextureScale = new Vector2(1f / 0.9f, 1f);
        }

        static Material GuideMat()
        {
            if (guideMat != null) return guideMat;
            // Dashes: a 2-texel texture, half opaque, tiled along the line.
            var tex = new Texture2D(4, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
            tex.SetPixels(new[] { Color.white, Color.white, Color.clear, Color.clear });
            tex.Apply(false, true);
            guideMat = new Material(Shader.Find("Sprites/Default")) { name = "CableRouteGuide", hideFlags = HideFlags.HideAndDontSave };
            guideMat.mainTexture = tex;
            return guideMat;
        }

        static int NearestSource(MainGameColony col, int tile)
        {
            int best = -1, bestD = int.MaxValue, reach = Reach(col);
            foreach (var t in col.Board.Tiles)
            {
                if (t.Broken || t.Building == MainGameBuildingId.None || t.Building == MainGameBuildingId.PowerCable) continue;
                bool source = t.Building == MainGameBuildingId.CommandPost || MainGameData.Get(t.Building).PowerOutput > 0;
                if (!source) continue;
                int d = col.Dist(tile, t.Index);
                if (d <= 0 || d > reach || d >= bestD) continue;
                best = t.Index;
                bestD = d;
            }
            return best;
        }

        static float PathLength(List<Vector3> path)
        {
            float l = 0f;
            for (int i = 1; i < path.Count; i++) l += Vector3.Distance(path[i - 1], path[i]);
            return l;
        }

        static void ClearGrowth()
        {
            haveGrowTip = false;
            growLaid = growTarget = growCount = -1;
            growShown = -1f;
            if (growGo != null) Object.Destroy(growGo);
            growGo = null;
            if (growMesh != null) Object.Destroy(growMesh);
            growMesh = null;
            if (guideGo != null) Object.Destroy(guideGo);
            guideGo = null;
        }

        static Mesh SpoolMesh()
        {
            if (spoolMesh != null) return spoolMesh;
            // Submesh 0 steel (flanges, axle, A-frame), submesh 1 wound cable.
            var steelV = new List<Vector3>(); var steelT = new List<int>(); var steelN = new List<Vector3>();
            var cabV = new List<Vector3>(); var cabT = new List<int>(); var cabN = new List<Vector3>();
            // Axle along +Z, sitting so the rim rests on y=0.
            const float flangeR = 0.42f;
            const float woundR = 0.33f;
            const float width = 0.36f;
            const float axleY = flangeR;
            AddCylinder(steelV, steelT, steelN, new Vector3(0f, axleY, 0f), 0.035f, width + 0.08f, 10, Vector3.forward);
            AddCylinder(steelV, steelT, steelN, new Vector3(0f, axleY, width * 0.5f + 0.02f), flangeR, 0.03f, 16, Vector3.forward);
            AddCylinder(steelV, steelT, steelN, new Vector3(0f, axleY, -width * 0.5f - 0.02f), flangeR, 0.03f, 16, Vector3.forward);
            // A-frame legs
            AddBox(steelV, steelT, steelN, new Vector3(-0.22f, axleY * 0.5f, width * 0.42f), new Vector3(0.04f, axleY, 0.04f), Quaternion.Euler(0f, 0f, 16f));
            AddBox(steelV, steelT, steelN, new Vector3(0.22f, axleY * 0.5f, width * 0.42f), new Vector3(0.04f, axleY, 0.04f), Quaternion.Euler(0f, 0f, -16f));
            AddBox(steelV, steelT, steelN, new Vector3(-0.22f, axleY * 0.5f, -width * 0.42f), new Vector3(0.04f, axleY, 0.04f), Quaternion.Euler(0f, 0f, 16f));
            AddBox(steelV, steelT, steelN, new Vector3(0.22f, axleY * 0.5f, -width * 0.42f), new Vector3(0.04f, axleY, 0.04f), Quaternion.Euler(0f, 0f, -16f));
            AddCylinder(cabV, cabT, cabN, new Vector3(0f, axleY, 0f), woundR, width, 16, Vector3.forward);

            spoolMesh = new Mesh { name = "CableSpool" };
            var allV = new List<Vector3>(steelV.Count + cabV.Count);
            var allN = new List<Vector3>(steelN.Count + cabN.Count);
            allV.AddRange(steelV); allV.AddRange(cabV);
            allN.AddRange(steelN); allN.AddRange(cabN);
            var cabTris = new int[cabT.Count];
            for (int i = 0; i < cabT.Count; i++) cabTris[i] = cabT[i] + steelV.Count;
            spoolMesh.SetVertices(allV);
            spoolMesh.SetNormals(allN);
            spoolMesh.subMeshCount = 2;
            spoolMesh.SetTriangles(steelT, 0);
            spoolMesh.SetTriangles(cabTris, 1);
            return spoolMesh;
        }

        static void AddCylinder(List<Vector3> v, List<int> t, List<Vector3> n,
            Vector3 center, float radius, float length, int sides, Vector3 axis)
        {
            axis.Normalize();
            var a = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var b = Vector3.Cross(axis, a);
            var h = axis * (length * 0.5f);
            int start = v.Count;
            for (int cap = 0; cap < 2; cap++)
            {
                var mid = center + (cap == 0 ? -h : h);
                var cn = cap == 0 ? -axis : axis;
                int cidx = v.Count;
                v.Add(mid); n.Add(cn);
                for (int s = 0; s < sides; s++)
                {
                    float ang = (Mathf.PI * 2f * s) / sides;
                    var p = mid + (a * Mathf.Cos(ang) + b * Mathf.Sin(ang)) * radius;
                    v.Add(p); n.Add(cn);
                }
                for (int s = 0; s < sides; s++)
                {
                    int s1 = (s + 1) % sides;
                    if (cap == 0) { t.Add(cidx); t.Add(cidx + 1 + s1); t.Add(cidx + 1 + s); }
                    else { t.Add(cidx); t.Add(cidx + 1 + s); t.Add(cidx + 1 + s1); }
                }
            }
            int ring0 = v.Count;
            for (int cap = 0; cap < 2; cap++)
            {
                var mid = center + (cap == 0 ? -h : h);
                for (int s = 0; s < sides; s++)
                {
                    float ang = (Mathf.PI * 2f * s) / sides;
                    var radial = (a * Mathf.Cos(ang) + b * Mathf.Sin(ang));
                    v.Add(mid + radial * radius);
                    n.Add(radial);
                }
            }
            for (int s = 0; s < sides; s++)
            {
                int s1 = (s + 1) % sides;
                t.Add(ring0 + s); t.Add(ring0 + sides + s); t.Add(ring0 + s1);
                t.Add(ring0 + s1); t.Add(ring0 + sides + s); t.Add(ring0 + sides + s1);
            }
        }

        // ── Materials ───────────────────────────────────────────────────────

        // Brian t419u: high-vis amber jacket (was near-black, lost on the rust ground), with a faint glow so it still reads at night.
        // Item 50: matte black / dark charcoal jacket, no glow, so cords blend into the base instead of sticking out.
        static Material CableMat() => cableMat ??= Lit("GroundCable", new Color(0.035f, 0.035f, 0.04f, 1f), 0f, 0.12f);
        static Material SpoolCableMat() => spoolCableMat ??= Lit("SpoolCable", new Color(0.09f, 0.09f, 0.10f, 1f), 0.45f, 0.32f);
        static Material SteelMat() => steelMat ??= Lit("CableStakeSteel", new Color(0.68f, 0.69f, 0.71f, 1f), 0.45f, 0.4f);

        static Material Glow(Material m, Color emission)
        {
            if (m != null && m.HasProperty("_EmissiveColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissiveColor", emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            return m;
        }

        static Material Lit(string name, Color color, float metallic, float smoothness)
        {
            var sh = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            var m = new Material(sh) { name = name, hideFlags = HideFlags.HideAndDontSave };
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", color);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            else m.color = color;
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            return m;
        }
    }

    /// <summary>Keeps the old mesh hidden if something re-enables it after construction finishes.</summary>
    sealed class MainGamePowerCableLegacyHide : MonoBehaviour
    {
        void LateUpdate() => MainGamePowerCableVisuals.HideLegacyMesh(gameObject);
    }
}
