using System.Collections.Generic;
using GameDevTV.RTS.Units;
using GameDevTV.RTS.Player;
using System;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-357: visible HDRP regolith burial mound around / over the Starship and colonist-occupied buildings.
    /// Uses the shared textured Martian regolith PBR material (albedo + normal). The mound grows with burial progress,
    /// closes over the Starship hull with a narrow airlock entrance, and is rebuilt from the saved tile state after a load.
    /// </summary>
    public sealed class MainGameRegolithBurialVisuals : MonoBehaviour
    {
        public const string MoundName = "Regolith Burial Mound";
        /// <summary>HGW-358: marker at the outer mouth of the protruding airlock tunnel (camp paths connect here).</summary>
        public const string TunnelMouthName = "Airlock Tunnel Mouth";
        const float CheckSeconds = 0.5f;
        static MainGameRegolithBurialVisuals instance;
        float nextCheck;
        readonly Dictionary<int, GameObject> mounds = new();
        readonly Dictionary<int, float> shown = new();
        readonly Dictionary<int, MainGameBuildingId> moundBuildings = new();
        bool starshipMoundHidden;

        public static void RequestRefresh()
        {
            if (instance != null) instance.nextCheck = 0f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ensure()
        {
            if (GameDevTV.RTS.Utilities.TTFastBoot.InBootScene) return;
            var existing = FindAnyObjectByType<MainGameRegolithBurialVisuals>();
            if (existing != null) { instance = existing; return; }
            var go = new GameObject("MainGameRegolithBurialVisuals");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MainGameRegolithBurialVisuals>();
        }

        void Update()
        {
            SyncStarshipInteriorMoundVisibility();
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + CheckSeconds;
            Refresh();
        }

        void SyncStarshipInteriorMoundVisibility()
        {
            bool hide = GameDevTV.RTS.UI.MainGameShipView3D.IsOpen || GameDevTV.RTS.UI.MainGameStarshipInteriorUI.IsOpen;
            if (hide == starshipMoundHidden) return;
            starshipMoundHidden = hide;
            foreach (var kv in mounds)
            {
                if (kv.Value == null) continue;
                if (moundBuildings.TryGetValue(kv.Key, out var bid) && bid == MainGameBuildingId.CommandPost)
                    kv.Value.SetActive(!hide);
            }
        }

        public string DebugReport = "";

        void Refresh()
        {
            DebugReport = $"active={MainGameController.IsActive} t={Time.unscaledTime:0.0}";
            if (!MainGameController.IsActive || MainGameController.Instance == null || MainGameController.Instance.Colony == null) return;
            var ctrl = MainGameController.Instance;
            var col = ctrl.Colony;
            var seen = new HashSet<int>();
            DebugReport += $" tiles={col.Board.Tiles.Count} year={col.CalendarYear:0.0}";
            foreach (var t in col.Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || !MainGameColony.IsColonistOccupiedBuilding(t.Building)) continue;
                if (t.Building == MainGameBuildingId.CommandPost
                    && (MainGameOutpostHub.IsOutpost || MainGameStarshipRetirement.ShouldRetireStarship(col)))
                    continue;
                float p = col.RegolithBurialProgress(t.Index);
                if (p <= 0.001f) continue;
                var b = FindBuilding(ctrl, t.Index, t.Building);
                if (b == null) { DebugReport += $" nobuilding {t.Index}"; continue; }
                seen.Add(t.Index);
                float q = Mathf.Round(p * 20f) / 20f;
                if (mounds.TryGetValue(t.Index, out var old) && old != null && old.transform.parent == b.transform
                    && shown.TryGetValue(t.Index, out float was) && Mathf.Abs(was - q) < 0.001f) continue;
                if (old != null) Destroy(old);
                try
                {
                    var m = BuildMound(b, t.Building, q);
                    mounds[t.Index] = m;
                    moundBuildings[t.Index] = t.Building;
                    if (m != null && t.Building == MainGameBuildingId.CommandPost && starshipMoundHidden)
                        m.SetActive(false);
                    DebugReport += $" built {t.Index}";
                }
                catch (Exception e) { DebugReport += $" exc {t.Index}: {e}"; }
                shown[t.Index] = q;
            }
            var remove = new List<int>();
            foreach (var kv in mounds)
                if (!seen.Contains(kv.Key) || kv.Value == null) remove.Add(kv.Key);
            foreach (int k in remove)
            {
                if (mounds[k] != null) Destroy(mounds[k]);
                mounds.Remove(k);
                moundBuildings.Remove(k);
                shown.Remove(k);
            }
        }

        static BaseBuilding FindBuilding(MainGameController ctrl, int tile, MainGameBuildingId id)
        {
            if (!ctrl.TryGetCell(tile, out Vector2Int cell)) return null;
            BaseBuilding best = null;
            float bestD = float.MaxValue;
            Vector3 c = ColonyTileGrid.CellToWorldOnGround(cell);
            foreach (var b in MainGameBuildingRegistry.PlacedBuildings)
            {
                if (b == null) continue;
                if (b.ResolvedBuildingSO == null || !MainGameCardMap.TryGetMainGameId(b.ResolvedBuildingSO, out var bid) || bid != id) continue;
                float d = ColonyTileGrid.HorizontalDistSq(b.transform.position, c);
                if (d < bestD) { bestD = d; best = b; }
            }
            float cellSize = Mathf.Max(1f, ColonyTileGrid.HexWidth);
            return bestD <= cellSize * cellSize * 2.25f ? best : null;
        }

        static GameObject BuildMound(BaseBuilding b, MainGameBuildingId id, float progress)
        {
            var root = b.transform;
            Bounds wb = new Bounds(root.position, Vector3.one);
            bool any = false;
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled) continue;
                if (r is ParticleSystemRenderer || r.GetComponentInParent<Canvas>() != null) continue;
                if (r.transform.name == MoundName || GameDevTV.RTS.Utilities.BuildingSlopeBerm.IsBerm(r.transform)) continue;
                if (r.GetComponent<TMPro.TMP_Text>() != null) continue;
                if (!any) { wb = r.bounds; any = true; } else wb.Encapsulate(r.bounds);
            }
            // Work in the building's local frame. The laid-down Starship can sit at a yaw inside an unrotated root,
            // so fit its mound to the hull's own long axis instead of the world-aligned box (which lets a diagonal
            // nose and aft poke out of an axis-aligned ellipse).
            Vector3 ls = root.lossyScale;
            var localPts = new List<Vector3>();
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled) continue;
                if (r is ParticleSystemRenderer || r.GetComponentInParent<Canvas>() != null) continue;
                if (r.transform.name == MoundName || GameDevTV.RTS.Utilities.BuildingSlopeBerm.IsBerm(r.transform)) continue;
                if (r.GetComponent<TMPro.TMP_Text>() != null) continue;
                Bounds rb = r.bounds;
                Vector3 c = rb.center, e = rb.extents;
                for (int ix = -1; ix <= 1; ix += 2)
                for (int iy = -1; iy <= 1; iy += 2)
                for (int iz = -1; iz <= 1; iz += 2)
                    localPts.Add(root.InverseTransformPoint(c + new Vector3(e.x * ix, e.y * iy, e.z * iz)));
            }
            Vector3 lc = root.InverseTransformPoint(wb.center);
            Vector3 ext = wb.extents;
            float hx = ext.x / Mathf.Max(0.001f, Mathf.Abs(ls.x));
            float hz = ext.z / Mathf.Max(0.001f, Mathf.Abs(ls.z));
            float height = wb.size.y / Mathf.Max(0.001f, Mathf.Abs(ls.y));
            float groundLocalY = root.InverseTransformPoint(new Vector3(wb.center.x, wb.min.y, wb.center.z)).y;
            float axisYaw = 0f;
            bool ship = id == MainGameBuildingId.CommandPost;
            if (ship && localPts.Count >= 4)
            {
                float mx = 0f, mz = 0f;
                foreach (var q in localPts) { mx += q.x; mz += q.z; }
                mx /= localPts.Count; mz /= localPts.Count;
                float cxx = 0f, czz = 0f, cxz = 0f;
                foreach (var q in localPts)
                {
                    float dx = q.x - mx, dz = q.z - mz;
                    cxx += dx * dx; czz += dz * dz; cxz += dx * dz;
                }
                axisYaw = 0.5f * Mathf.Atan2(2f * cxz, cxx - czz);
                Vector3 along0 = new Vector3(Mathf.Cos(axisYaw), 0f, Mathf.Sin(axisYaw));
                Vector3 perp0 = new Vector3(-along0.z, 0f, along0.x);
                float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue;
                float minY = float.MaxValue, maxY = float.MinValue;
                foreach (var q in localPts)
                {
                    float u = Vector3.Dot(q, along0), v = Vector3.Dot(q, perp0);
                    if (u < minU) minU = u; if (u > maxU) maxU = u;
                    if (v < minV) minV = v; if (v > maxV) maxV = v;
                    if (q.y < minY) minY = q.y; if (q.y > maxY) maxY = q.y;
                }
                hx = Mathf.Max(0.5f, (maxU - minU) * 0.5f);
                hz = Mathf.Max(0.5f, (maxV - minV) * 0.5f);
                float midU = (minU + maxU) * 0.5f, midV = (minV + maxV) * 0.5f;
                lc = along0 * midU + perp0 * midV;
                lc.y = (minY + maxY) * 0.5f;
                height = Mathf.Max(0.5f, maxY - minY);
                groundLocalY = minY;
            }

            // HGW-416: finished burial fully envelopes the entire roof and walls (leaving just the airlock cutout clear).
            float coverTop = height * (ship ? 1.26f : 1.18f) * Mathf.Lerp(0.25f, 1f, progress);
            float skirt = Mathf.Max(hx, hz) * (ship ? 0.30f : 0.28f) * Mathf.Lerp(0.5f, 1f, progress);

            // Entrance cutout (Brian 2026-12-26: "How do colonists exit when it's burried?"): a U-shaped gap on the
            // exit side where the regolith drops to ground level, framed by a reinforced airlock portal.
            Vector3 exitLocal = EntranceDirectionLocal(b, root, id, lc);
            float exitAngle = Mathf.Atan2(exitLocal.z, exitLocal.x);
            float scaleXZ = Mathf.Max(0.001f, (Mathf.Abs(ls.x) + Mathf.Abs(ls.z)) * 0.5f);
            float doorHalfWidth = (ship ? 1.9f : 1.05f) / scaleXZ;   // clear walking width / 2, local units
            float innerR = Mathf.Max(0.3f, Mathf.Min(hx, hz) * 0.9f);
            float cutHalfAngle = Mathf.Clamp(Mathf.Atan2(doorHalfWidth, innerR), 8f * Mathf.Deg2Rad, 22f * Mathf.Deg2Rad);
            float blendAngle = cutHalfAngle * 0.55f;
            Vector3 along = new Vector3(Mathf.Cos(axisYaw), 0f, Mathf.Sin(axisYaw));
            Vector3 perp = new Vector3(-along.z, 0f, along.x);
            float exitFrame = Mathf.Atan2(Vector3.Dot(exitLocal, perp), Vector3.Dot(exitLocal, along));
            // HGW-390 / HGW-416: keep the outer skirt clear of neighbouring buildings, but NEVER shrink hx/hz below
            // the building's own visual footprint (shrinking hx/hz created narrow off-center cones leaving half the dome exposed).
            {
                float baseR = Mathf.Max(hx, hz) * 1.05f;
                float fit = BurialFootprintFit(b, root, lc, hx * 1.05f + skirt, hz * 1.05f + skirt, axisYaw, scaleXZ, ship);
                float maxAllowed = (baseR + skirt) * fit;
                skirt = Mathf.Clamp(maxAllowed - baseR, Mathf.Max(hx, hz) * 0.10f, skirt);
            }

            const int seg = 112;
            const int rings = 7;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            // HGW-416: broad sculpted domed regolith berm that smoothly envelopes the full roof & walls of both
            // Habitat Domes / buildings and the Starship fuselage, instead of a pointy narrow cone.
            float[] radial = ship
                ? new[] { 1f, 0.95f, 0.87f, 0.74f, 0.56f, 0.32f, 0.0f }
                : new[] { 1f, 0.96f, 0.89f, 0.77f, 0.59f, 0.32f, 0.0f };
            float[] rise = ship
                ? new[] { 0f, 0.36f, 0.70f, 0.92f, 1.01f, 1.05f, 1.07f }
                : new[] { 0f, 0.42f, 0.76f, 0.94f, 1.02f, 1.06f, 1.08f };
            for (int j = 0; j < rings; j++)
            {
                for (int i = 0; i <= seg; i++)
                {
                    float a = i / (float)seg * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    float rx = (hx * (ship ? 1.10f : 1.05f) + skirt) * radial[j];
                    float rz = (hz * (ship ? 1.09f : 1.05f) + skirt) * radial[j];
                    // Gentle angular variation only: strong per-angle height scaling made radial ridges (stripes) from the apex.
                    float lump = 1f + 0.02f * Mathf.Sin(a * 5f + 1.3f) + 0.012f * Mathf.Sin(a * 11f + 0.4f);
                    float y = groundLocalY + coverTop * rise[j] * lump - 0.03f;
                    // Fuller shoulders cover the Starship's aft flaps near the ends without increasing
                    // the mound's maximum length or width (and without moving closer to neighbouring buildings).
                    float u = ca, v = sa;
                    if (ship)
                    {
                        const float fullness = 0.72f;
                        u = ca == 0f ? 0f : Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), fullness);
                        v = sa == 0f ? 0f : Mathf.Sign(sa) * Mathf.Pow(Mathf.Abs(sa), fullness);
                    }
                    float x = lc.x + along.x * (u * rx) + perp.x * (v * rz);
                    float z = lc.z + along.z * (u * rx) + perp.z * (v * rz);
                    // Seat the outer toe on the terrain.
                    if (j <= 1)
                    {
                        Vector3 w = root.TransformPoint(new Vector3(x, groundLocalY, z));
                        float ty = ColonyTileGrid.SampleTerrainY(w);
                        float ly = root.InverseTransformPoint(new Vector3(w.x, ty, w.z)).y;
                        y = Mathf.Min(y, ly + (j == 0 ? 0.02f : coverTop * rise[j] * lump));
                        if (j == 0) y = ly - 0.05f;
                    }
                    // U cutout: flat floor at ground level across the doorway, sloping walls up to the mound crest.
                    // The Starship starts as a closed mound and receives a straight-sided entrance trench below.
                    float da = Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, exitFrame * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
                    if (!ship && j <= 2 && da < cutHalfAngle + blendAngle)
                    {
                        float k = da <= cutHalfAngle ? 0f : Mathf.SmoothStep(0f, 1f, (da - cutHalfAngle) / blendAngle);
                        float floorY = groundLocalY + 0.02f;
                        y = Mathf.Lerp(floorY, y, k);
                    }
                    verts.Add(new Vector3(x, y, z));
                    uvs.Add(new Vector2(x * 0.35f, z * 0.35f));
                }
            }
            int stride = seg + 1;
            for (int j = 0; j < rings - 1; j++)
            {
                for (int i = 0; i < seg; i++)
                {
                    int a0 = j * stride + i, a1 = a0 + 1, b0 = a0 + stride, b1 = b0 + 1;
                    tris.Add(a0); tris.Add(b0); tris.Add(a1);
                    tris.Add(a1); tris.Add(b0); tris.Add(b1);
                    // back faces so the mound reads from inside too
                    tris.Add(a0); tris.Add(a1); tris.Add(b0);
                    tris.Add(a1); tris.Add(b1); tris.Add(b0);
                }
            }
            if (ship)
                CutStarshipEntrance(root, lc, groundLocalY, exitAngle, hx, hz, skirt, doorHalfWidth, scaleXZ, axisYaw,
                    verts, uvs, tris);
            var mesh = new Mesh { name = "RegolithBurialMound" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            ApplyWorldPlanarUvs(mesh, root);
            var go = new GameObject(MoundName);
            go.layer = root.gameObject.layer;
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            BuildAirlockPortal(go.transform, root, lc, groundLocalY, exitAngle, hx, hz, skirt, doorHalfWidth, coverTop, scaleXZ, ship, axisYaw);
            mr.sharedMaterial = ColonyBuildingFmvVisuals.GetSharedRegolithMaterial();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return go;
        }
    
        /// <summary>
        /// HGW-390: scale factor (&lt;= 1) for the burial mound so its outer toe plus the airlock tunnel stays inside the
        /// host's tile pad and short of every neighbouring building's footprint.
        /// </summary>
        static float BurialFootprintFit(BaseBuilding host, Transform root, Vector3 lc, float rx, float rz, float axisYaw, float scaleXZ, bool ship)
        {
            float outerLocal = Mathf.Max(rx, rz);
            float outerWorld = outerLocal * scaleXZ;
            if (outerWorld < 0.05f) return 1f;
            float protrudeWorld = (ship ? 2.0f : 1.7f) * StarshipCommandPostMesh.WorldPerMeter;
            Vector3 cw = root.TransformPoint(new Vector3(lc.x, 0f, lc.z));
            // Host pad: a single tile's flat-to-flat half width for ordinary buildings; the Starship keeps its own
            // hull-sized pad and is limited only by its neighbours.
            float allowed = ship ? float.MaxValue : ColonyTileGrid.TileSize * 0.8660254f - 0.12f;
            foreach (var o in MainGameBuildingRegistry.PlacedBuildings)
            {
                if (o == null || o == host) continue;
                if (MainGamePowerCableVisuals.IsPowerCableBuilding(o)) continue;
                if (!TryFootprint(o, out Bounds ob)) continue;
                float dx = Mathf.Max(0f, Mathf.Max(ob.min.x - cw.x, cw.x - ob.max.x));
                float dz = Mathf.Max(0f, Mathf.Max(ob.min.z - cw.z, cw.z - ob.max.z));
                float gap = Mathf.Sqrt(dx * dx + dz * dz);
                // Centre inside a neighbour footprint: fall back to the neighbour centre distance.
                if (gap <= 0.001f)
                {
                    Vector3 oc = o.transform.position;
                    gap = Vector2.Distance(new Vector2(cw.x, cw.z), new Vector2(oc.x, oc.z)) * 0.5f;
                }
                allowed = Mathf.Min(allowed, gap - 0.25f);
            }
            // The steel airlock tunnel is narrow and follows the exit path, so it is not subtracted from the mound radius.
            float target = allowed;
            float minOuter = ship ? 3.0f : 0.9f;
            target = Mathf.Max(target, Mathf.Min(minOuter, outerWorld));
            if (target >= outerWorld) return 1f;
            return Mathf.Clamp(target / outerWorld, 0.15f, 1f);
        }

        /// <summary>Horizontal footprint of a building's solid structure (no dressing, mounds, vision or particles).</summary>
        static bool TryFootprint(BaseBuilding b, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (var r in b.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled) continue;
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                if (r.GetComponentInParent<Canvas>() != null) continue;
                if (r.transform.name == "Vision") continue;
                if (r.GetComponent<TMPro.TMP_Text>() != null) continue;
                if (GameDevTV.RTS.Utilities.BuildingSlopeBerm.IsBerm(r.transform)) continue;
                if (UnderMound(r.transform, b.transform)) continue;
                if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds);
            }
            return any;
        }

        static bool UnderMound(Transform t, Transform root)
        {
            for (; t != null && t != root; t = t.parent)
                if (t.name == MoundName) return true;
            return false;
        }

        /// <summary>Local horizontal direction (building frame) of the exit colonists use.</summary>
        static Vector3 EntranceDirectionLocal(BaseBuilding b, Transform root, MainGameBuildingId id, Vector3 lc)
        {
            Vector3 worldDir;
            if (id == MainGameBuildingId.CommandPost && StarshipCommandPostMesh.UseStarship)
            {
                // Starship: ground exit at the foot of the crew lift / elevator gantry beside the airlock.
                Vector3 exit = StarshipCommandPostMesh.GroundExitSpot(root);
                worldDir = exit - root.TransformPoint(new Vector3(lc.x, 0f, lc.z));
            }
            else if (id == MainGameBuildingId.Habitat)
                worldDir = root.TransformDirection(InteriorMeshBuilder.Radial(HabitatInteriorLayout.AirlockDeg)); // habitat airlock vestibule
            else if (id == MainGameBuildingId.Greenhouse)
                worldDir = root.TransformDirection(Vector3.right); // end airlock vestibule
            else
                worldDir = root.TransformDirection(Vector3.back); // front doorway / colonist entry side
            Vector3 local = root.InverseTransformDirection(worldDir);
            local.y = 0f;
            return local.sqrMagnitude < 1e-6f ? Vector3.back : local.normalized;
        }

        static Material steelMat;

        static Material SteelMaterial()
        {
            if (steelMat != null) return steelMat;
            steelMat = GameDevTV.RTS.Utilities.TTShader.CreateLit("RegolithBurialAirlockSteel");
            if (steelMat == null) return null;
            var col = new Color(0.66f, 0.67f, 0.68f, 1f);
            if (steelMat.HasProperty("_BaseColor")) steelMat.SetColor("_BaseColor", col);
            if (steelMat.HasProperty("_Color")) steelMat.SetColor("_Color", col);
            if (steelMat.HasProperty("_Metallic")) steelMat.SetFloat("_Metallic", 0.85f);
            if (steelMat.HasProperty("_Smoothness")) steelMat.SetFloat("_Smoothness", 0.42f);
            return steelMat;
        }

        static GameObject SteelBox(Transform parent, string name, Vector3 localPos, Quaternion localRot, Vector3 size)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            var colr = box.GetComponent<Collider>();
            if (colr != null) Destroy(colr);
            box.layer = parent.gameObject.layer;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = localPos;
            box.transform.localRotation = localRot;
            box.transform.localScale = size;
            var mr = box.GetComponent<MeshRenderer>();
            var m = SteelMaterial();
            if (m != null) mr.sharedMaterial = m;
            return box;
        }

        static void SplitMoundPolygon(List<Vector3> input, Vector3 origin, Vector3 normal,
            List<Vector3> inside, List<Vector3> outside)
        {
            inside.Clear();
            outside.Clear();
            for (int i = 0; i < input.Count; i++)
            {
                Vector3 a = input[i], b = input[(i + 1) % input.Count];
                float da = Vector3.Dot(a - origin, normal), db = Vector3.Dot(b - origin, normal);
                bool ia = da >= 0f, ib = db >= 0f;
                if (ia) inside.Add(a); else outside.Add(a);
                if (ia != ib)
                {
                    Vector3 p = Vector3.LerpUnclamped(a, b, da / (da - db));
                    inside.Add(p);
                    outside.Add(p);
                }
            }
        }

        static void AddMoundTriangle(List<Vector3> verts, List<Vector2> uvs, List<int> tris, Vector3 a, Vector3 b, Vector3 c)
        {
            if (Vector3.Cross(b - a, c - a).sqrMagnitude < 1e-12f) return;
            int n = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            uvs.Add(new Vector2(a.x * 0.35f, a.z * 0.35f));
            uvs.Add(new Vector2(b.x * 0.35f, b.z * 0.35f));
            uvs.Add(new Vector2(c.x * 0.35f, c.z * 0.35f));
            tris.Add(n); tris.Add(n + 1); tris.Add(n + 2);
            tris.Add(n); tris.Add(n + 2); tris.Add(n + 1);
        }

        /// <summary>
        /// Clip only the outer exit side of the closed Starship mound along three straight planes.
        /// All trench dimensions are measured in world space (converted from metres), so the entrance has parallel sides.
        /// </summary>
        static void CutStarshipEntrance(Transform root, Vector3 lc, float groundLocalY, float exitAngle,
            float hx, float hz, float skirt, float doorHalfWidth, float scaleXZ, float axisYaw,
            List<Vector3> verts, List<Vector2> uvs, List<int> tris)
        {
            const float wpm = StarshipCommandPostMesh.WorldPerMeter;
            Vector3 dir = new Vector3(Mathf.Cos(exitAngle), 0f, Mathf.Sin(exitAngle));
            Vector3 side = new Vector3(-dir.z, 0f, dir.x);
            Vector3 along = new Vector3(Mathf.Cos(axisYaw), 0f, Mathf.Sin(axisYaw));
            Vector3 perp = new Vector3(-along.z, 0f, along.x);
            float c = Vector3.Dot(dir, along), sn = Vector3.Dot(dir, perp);
            float wallR = 1f / Mathf.Sqrt((c * c) / Mathf.Max(0.01f, hx * hx) + (sn * sn) / Mathf.Max(0.01f, hz * hz));
            float toeR = wallR * 0.92f + skirt;
            float endR = toeR + 2.0f * wpm / scaleXZ;
            float startR = Mathf.Max(wallR * 0.72f, endR - 3.4f / scaleXZ);

            Vector3 baseLocal = new Vector3(lc.x, groundLocalY, lc.z);
            Vector3 origin = root.TransformPoint(baseLocal);
            Vector3 wd = root.TransformVector(dir); wd.y = 0f; wd.Normalize();
            Vector3 ws = root.TransformVector(side); ws.y = 0f; ws.Normalize();

            // The trench ends at the outer faces of the steel portal walls.
            float halfWidthMetres = (doorHalfWidth + 0.28f / scaleXZ) * root.TransformVector(side).magnitude / wpm;
            float halfWidth = halfWidthMetres * wpm;

            float inner = root.TransformVector(dir * startR).magnitude;
            float outer = root.TransformVector(dir * endR).magnitude;
            Transform frame = StarshipCommandPostMesh.HasSeatedShip(root) ? StarshipCommandPostMesh.ShipFrame(root) : null;
            float step = 0.2f * wpm;
            if (frame != null)
            {
                // Keep every part of the open trench outside the Starship hull, with 1 m of regolith over its side.
                const float marginMetres = 1f;
                float candidate = inner;
                for (float t = inner; t <= outer + step; t += step)
                {
                    for (int k = 0; k <= 12; k++)
                    {
                        float s = Mathf.Lerp(-halfWidth, halfWidth, k / 12f);
                        Vector3 local = frame.InverseTransformPoint(origin + wd * t + ws * s);
                        float sx = -local.x / StarshipCommandPostMesh.MeterToLocal;
                        float sz = -local.z / StarshipCommandPostMesh.MeterToLocal;
                        if (sx >= StarshipCommandPostMesh.AftX - marginMetres && sx <= StarshipCommandPostMesh.TipX + marginMetres
                            && Mathf.Abs(sz) <= StarshipCommandPostMesh.FullHullHalfWidthMeters + marginMetres)
                        {
                            candidate = t + step;
                            break;
                        }
                    }
                }
                inner = candidate;
            }

            Vector3[] normals = { wd, ws, -ws };
            Vector3[] origins = { origin + wd * inner, origin - ws * halfWidth, origin + ws * halfWidth };
            var nv = new List<Vector3>();
            var nuv = new List<Vector2>();
            var nt = new List<int>();
            float floorLocal = groundLocalY + 0.02f;
            float roofTopLocal = groundLocalY + (2.4f + 0.22f) / scaleXZ - 0.05f;

            // Each original quad consists of two front triangles followed by their two back faces.
            for (int q = 0; q < tris.Count; q += 12)
            {
                for (int face = 0; face < 2; face++)
                {
                    int ti = q + face * 3;
                    var remaining = new List<Vector3> {
                        root.TransformPoint(verts[tris[ti]]),
                        root.TransformPoint(verts[tris[ti + 1]]),
                        root.TransformPoint(verts[tris[ti + 2]])
                    };
                    for (int plane = 0; plane < 3 && remaining.Count >= 3; plane++)
                    {
                        var inside = new List<Vector3>();
                        var outside = new List<Vector3>();
                        SplitMoundPolygon(remaining, origins[plane], normals[plane], inside, outside);
                        for (int k = 1; k + 1 < outside.Count; k++)
                            AddMoundTriangle(nv, nuv, nt, root.InverseTransformPoint(outside[0]),
                                root.InverseTransformPoint(outside[k]), root.InverseTransformPoint(outside[k + 1]));
                        remaining = inside;
                    }
                    if (remaining.Count < 3) continue;

                    var floor = new List<Vector3>(remaining.Count);
                    foreach (Vector3 p in remaining)
                    {
                        Vector3 l = root.InverseTransformPoint(p);
                        l.y = Mathf.Min(l.y, floorLocal);
                        floor.Add(l);
                    }
                    for (int k = 1; k + 1 < floor.Count; k++)
                        AddMoundTriangle(nv, nuv, nt, floor[0], floor[k], floor[k + 1]);

                    // Vertical trench walls follow the clipped surface exactly.
                    for (int k = 0; k < remaining.Count; k++)
                    {
                        int next = (k + 1) % remaining.Count;
                        for (int plane = 0; plane < 3; plane++)
                        {
                            float da = Vector3.Dot(remaining[k] - origins[plane], normals[plane]);
                            float db = Vector3.Dot(remaining[next] - origins[plane], normals[plane]);
                            if (Mathf.Abs(da) > 0.0001f || Mathf.Abs(db) > 0.0001f) continue;

                            Vector3 a = root.InverseTransformPoint(remaining[k]);
                            Vector3 b = root.InverseTransformPoint(remaining[next]);
                            Vector3 af = floor[k], bf = floor[next];
                            if (plane == 0)
                            {
                                // Leave the covered steel passage open; close only the regolith above its roof.
                                float baseY = roofTopLocal;
                                if (a.y <= baseY && b.y <= baseY) continue;
                                if (a.y < baseY || b.y < baseY)
                                {
                                    Vector3 mid = Vector3.LerpUnclamped(a, b, (baseY - a.y) / (b.y - a.y));
                                    if (a.y < baseY) a = mid; else b = mid;
                                }
                                af = a; bf = b;
                                af.y = baseY; bf.y = baseY;
                            }
                            AddMoundTriangle(nv, nuv, nt, a, b, bf);
                            AddMoundTriangle(nv, nuv, nt, a, bf, af);
                            break;
                        }
                    }
                }
            }
            verts.Clear(); verts.AddRange(nv);
            uvs.Clear(); uvs.AddRange(nuv);
            tris.Clear(); tris.AddRange(nt);
        }

        /// <summary>Reinforced airlock portal: two retaining bulkhead walls flanking the cutout plus a lintel frame.</summary>
        static void BuildAirlockPortal(Transform mound, Transform root, Vector3 lc, float groundLocalY, float exitAngle,
            float hx, float hz, float skirt, float doorHalfWidth, float coverTop, float scaleXZ, bool ship, float axisYaw)
        {
            Vector3 dir = new Vector3(Mathf.Cos(exitAngle), 0f, Mathf.Sin(exitAngle));
            Vector3 side = new Vector3(-dir.z, 0f, dir.x);
            // Distance from centre to the hull / wall along the exit direction (ellipse in the hull frame), and out to the mound toe.
            Vector3 along = new Vector3(Mathf.Cos(axisYaw), 0f, Mathf.Sin(axisYaw));
            Vector3 perp = new Vector3(-along.z, 0f, along.x);
            float c = Vector3.Dot(dir, along), sn = Vector3.Dot(dir, perp);
            float wallR = 1f / Mathf.Sqrt((c * c) / Mathf.Max(0.01f, hx * hx) + (sn * sn) / Mathf.Max(0.01f, hz * hz));
            float toeR = wallR * 0.92f + skirt;
            // Brian 2026-12-26 ("How do you get out of the starship when it's burried?"): the steel airlock tunnel
            // runs out past the outer regolith toe as a bunker-style entrance (~1.8 m proud of the slope) so the
            // exit is unmistakable from the default camera and meets a camp path cleanly.
            float protrude = (ship ? 2.0f : 1.7f) * StarshipCommandPostMesh.WorldPerMeter / scaleXZ;
            float endR = toeR + protrude;
            float startR = Mathf.Max(wallR * 0.72f, endR - (ship ? 3.4f : 2.2f) / scaleXZ);
            if (ship && StarshipCommandPostMesh.HasSeatedShip(root))
            {
                // Covered passage from the outer portal to the upper airlock and crew lift.
                // The outer tunnel mouth stays where it was, so camp paths and exits are unchanged.
                Vector3 hatch = root.InverseTransformPoint(StarshipCommandPostMesh.AirlockHatchSpot(root)) - lc;
                Vector3 lift = root.InverseTransformPoint(StarshipCommandPostMesh.CageBottomSpot(root)) - lc;
                hatch.y = 0f; lift.y = 0f;
                float inner = Mathf.Min(Vector3.Dot(hatch, dir), Vector3.Dot(lift, dir))
                    - 1.0f * StarshipCommandPostMesh.WorldPerMeter / scaleXZ;
                startR = Mathf.Min(startR, inner);
            }
            float length = Mathf.Max(0.5f, endR - startR);
            float midR = (startR + endR) * 0.5f;
            float wallT = 0.28f / scaleXZ;
            float wallH = (ship ? 2.4f : 1.7f) / scaleXZ;
            Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);
            float groundY = groundLocalY;
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 p = lc + dir * midR + side * (s * (doorHalfWidth + wallT * 0.5f));
                p.y = groundY + wallH * 0.5f - 0.05f;
                SteelBox(mound, s < 0 ? "Airlock Bulkhead L" : "Airlock Bulkhead R", p, rot, new Vector3(wallT, wallH, length));
                // Angled retaining wing at the outer end, holding back the regolith slope.
                Vector3 wp = lc + dir * (endR - 0.2f / scaleXZ) + side * (s * (doorHalfWidth + wallT * 2.2f));
                wp.y = groundY + wallH * 0.32f - 0.05f;
                SteelBox(mound, s < 0 ? "Airlock Wing L" : "Airlock Wing R", wp, rot * Quaternion.Euler(0f, s * 35f, 0f),
                    new Vector3(wallT * 0.8f, wallH * 0.64f, 1.2f / scaleXZ));
            }
            // Portal lintel across the top of the entrance, leaving head clearance for colonists.
            float lintelH = 0.32f / scaleXZ;
            Vector3 lp = lc + dir * (endR - 0.35f / scaleXZ);
            lp.y = groundY + wallH + lintelH * 0.5f - 0.05f;
            SteelBox(mound, "Airlock Portal Lintel", lp, rot, new Vector3((doorHalfWidth + wallT) * 2f + wallT, lintelH, 0.55f / scaleXZ));
            // Hazard-ochre marker band on the lintel so the exit reads at a glance.
            var band = SteelBox(mound, "Airlock Portal Band", lp + Vector3.up * (lintelH * 0.55f), rot,
                new Vector3((doorHalfWidth + wallT) * 2f + wallT * 1.05f, lintelH * 0.22f, 0.58f / scaleXZ));
            var bmr = band.GetComponent<MeshRenderer>();
            var bm = GameDevTV.RTS.Utilities.TTShader.CreateLit("RegolithBurialAirlockBand");
            if (bm != null)
            {
                var ochre = new Color(0.85f, 0.48f, 0.12f, 1f);
                if (bm.HasProperty("_BaseColor")) bm.SetColor("_BaseColor", ochre);
                if (bm.HasProperty("_Metallic")) bm.SetFloat("_Metallic", 0.3f);
                bmr.sharedMaterial = bm;
            }
            // Threshold plate at ground level through the cutout and out to the tunnel mouth.
            Vector3 tp = lc + dir * midR;
            tp.y = groundY + 0.03f;
            SteelBox(mound, "Airlock Threshold", tp, rot, new Vector3(doorHalfWidth * 2f, 0.06f / scaleXZ, length));
            // Roof slab over the protruding tunnel section (bunker roof), sitting on the retaining walls.
            float roofT = 0.22f / scaleXZ;
            float roofLen = ship ? length : Mathf.Min(length, (endR - toeR) + 1.2f / scaleXZ);
            Vector3 rp = lc + dir * (endR - roofLen * 0.5f);
            rp.y = groundY + wallH + roofT * 0.5f - 0.05f;
            SteelBox(mound, "Airlock Tunnel Roof", rp, rot, new Vector3((doorHalfWidth + wallT) * 2f + wallT * 1.2f, roofT, roofLen));
            // Outer portal frame at the tunnel mouth: side posts already formed by the walls, plus a lintel with the hazard band.
            Vector3 op = lc + dir * (endR + 0.05f / scaleXZ);
            op.y = groundY + wallH + lintelH * 0.5f - 0.05f;
            SteelBox(mound, "Airlock Tunnel Mouth Lintel", op, rot, new Vector3((doorHalfWidth + wallT) * 2f + wallT * 1.6f, lintelH * 1.3f, 0.45f / scaleXZ));
            var ob = SteelBox(mound, "Airlock Tunnel Mouth Band", op + Vector3.up * (lintelH * 0.75f), rot,
                new Vector3((doorHalfWidth + wallT) * 2f + wallT * 1.7f, lintelH * 0.3f, 0.48f / scaleXZ));
            if (bm != null) ob.GetComponent<MeshRenderer>().sharedMaterial = bm;
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 pp = lc + dir * (endR + 0.05f / scaleXZ) + side * (s * (doorHalfWidth + wallT * 0.5f));
                pp.y = groundY + (wallH + lintelH) * 0.5f - 0.05f;
                SteelBox(mound, s < 0 ? "Airlock Mouth Post L" : "Airlock Mouth Post R", pp, rot, new Vector3(wallT * 1.4f, wallH + lintelH, 0.45f / scaleXZ));
            }
            var mouth = new GameObject(TunnelMouthName);
            mouth.transform.SetParent(mound, false);
            Vector3 mp = lc + dir * (endR + 0.3f / scaleXZ);
            mp.y = groundY;
            mouth.transform.localPosition = mp;
        }

        /// <summary>
        /// World-space planar / box-projected UVs at terrain-like scale, split per triangle by dominant face axis, so the
        /// regolith texture keeps an even grain on the slopes instead of stretching or striping radially.
        /// </summary>
        static void ApplyWorldPlanarUvs(Mesh mesh, Transform root)
        {
            const float tile = 0.35f; // texture repeats about every 2.9 m, matching the terrain grain
            var v = mesh.vertices;
            var tris = mesh.triangles;
            var nv = new Vector3[tris.Length];
            var nuv = new Vector2[tris.Length];
            var nt = new int[tris.Length];
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector3 a = root.TransformPoint(v[tris[i]]), b = root.TransformPoint(v[tris[i + 1]]), c = root.TransformPoint(v[tris[i + 2]]);
                Vector3 n = Vector3.Cross(b - a, c - a);
                float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
                for (int k = 0; k < 3; k++)
                {
                    Vector3 w = k == 0 ? a : k == 1 ? b : c;
                    nv[i + k] = v[tris[i + k]];
                    Vector2 uv = ay >= ax && ay >= az ? new Vector2(w.x, w.z)
                        : ax >= az ? new Vector2(w.z, w.y) : new Vector2(w.x, w.y);
                    nuv[i + k] = uv * tile;
                    nt[i + k] = i + k;
                }
            }
            mesh.Clear();
            if (nv.Length > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = nv;
            mesh.uv = nuv;
            mesh.triangles = nt;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
        }
    }
}
