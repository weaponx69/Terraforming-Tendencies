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
    /// leaves the roof crown / airlock side readable, and is rebuilt from the saved tile state after a load.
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
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + CheckSeconds;
            Refresh();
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
                try { mounds[t.Index] = BuildMound(b, t.Building, q); DebugReport += $" built {t.Index}"; }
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

            // Finished burial caps over the roof / fuselage: mound apex above the structure top.
            float coverTop = height * (ship ? 1.25f : 1.20f) * Mathf.Lerp(0.25f, 1f, progress);
            float skirt = Mathf.Max(hx, hz) * (ship ? 0.28f : 0.45f) * Mathf.Lerp(0.5f, 1f, progress);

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
            // HGW-390: keep the mound (and its protruding airlock tunnel) inside the host building's own pad, clear of
            // neighbouring buildings. The renderer-fitted ellipse plus skirt used to spread 6-25 m wide and swallow
            // adjacent wind turbines and habitats.
            {
                float fit = BurialFootprintFit(b, root, lc, hx * 0.92f + skirt, hz * 0.92f + skirt, axisYaw, scaleXZ, ship);
                hx *= fit; hz *= fit; skirt *= fit;
            }

            const int seg = 112;
            const int rings = 7;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            // Solid lumpy mound: outer toe on the ground, slopes up over the walls / hull, and closes at a centre
            // apex above the roof so a finished burial caps the whole structure (no open hole on top).
            // Starship: a wide plateau / capsule ridge that stays high across the fuselage, then closes over the top.
            float[] radial = ship
                ? new[] { 1f, 0.98f, 0.94f, 0.86f, 0.68f, 0.38f, 0.0f }
                : new[] { 1f, 0.84f, 0.66f, 0.48f, 0.31f, 0.15f, 0.0f };
            float[] rise = ship
                ? new[] { 0f, 0.42f, 0.78f, 0.96f, 1.04f, 1.06f, 1.08f }
                : new[] { 0f, 0.34f, 0.60f, 0.79f, 0.91f, 0.98f, 1f };
            for (int j = 0; j < rings; j++)
            {
                for (int i = 0; i <= seg; i++)
                {
                    float a = i / (float)seg * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    float rx = (hx * 0.92f + skirt) * radial[j];
                    float rz = (hz * 0.92f + skirt) * radial[j];
                    // Gentle angular variation only: strong per-angle height scaling made radial ridges (stripes) from the apex.
                    float lump = 1f + 0.02f * Mathf.Sin(a * 5f + 1.3f) + 0.012f * Mathf.Sin(a * 11f + 0.4f);
                    float y = groundLocalY + coverTop * rise[j] * lump - 0.03f;
                    float x = lc.x + along.x * (ca * rx) + perp.x * (sa * rz);
                    float z = lc.z + along.z * (ca * rx) + perp.z * (sa * rz);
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
                    float da = Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, exitFrame * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
                    // U cutout only on the outer side rings, so the roof cap stays closed over the hull.
                    if (j <= 2 && da < cutHalfAngle + blendAngle)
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
            float roofLen = Mathf.Min(length, (endR - toeR) + 1.2f / scaleXZ);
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
            mesh.vertices = nv;
            mesh.uv = nuv;
            mesh.triangles = nt;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
        }
    }
}
