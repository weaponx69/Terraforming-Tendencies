using System.Collections.Generic;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-358: terrain-conforming HDRP visuals for built and ordered camp paths. Each path tile is a compacted,
    /// sintered-stone paved pad; arms run to the shared edge with neighbouring path tiles so the paving joins
    /// seamlessly, and spurs run into neighbouring building entrances and buried airlock tunnel mouths.
    /// </summary>
    public sealed class MainGameCampPathVisuals : MonoBehaviour
    {
        public static MainGameCampPathVisuals Instance { get; private set; }
        public const string RootName = "Camp Path Visuals";
        const float CheckSeconds = 0.4f;
        /// <summary>Half width of the paved walkway (world units; 1 m = 0.4 units, so ~1.7 m wide).</summary>
        public const float HalfWidth = 0.42f;
        const float Lift = 0.06f;

        float nextCheck;
        int lastVersion = -1;
        int lastBuilt = -1, lastOrdered = -1, lastWorldSig = -1;
        GameObject strokePreviewGo;
        MainGameColony lastColony;
        GameObject builtGo, orderedGo, previewGo;
        Material pavedMat, gradedMat, previewMat;

        static readonly List<Vector3> builtCenters = new();
        static readonly List<int> builtTiles = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ensure()
        {
            if (GameDevTV.RTS.Utilities.TTFastBoot.InBootScene) return;
            if (FindAnyObjectByType<MainGameCampPathVisuals>() != null) return;
            var go = new GameObject(RootName);
            DontDestroyOnLoad(go);
            go.AddComponent<MainGameCampPathVisuals>();
        }

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        void Update()
        {
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + CheckSeconds;
            Refresh();
        }

        public void ForceRefresh() { lastVersion = -1; Refresh(); }

        void Refresh()
        {
            var ctrl = MainGameController.Instance;
            if (!MainGameController.IsActive || ctrl == null || ctrl.Colony == null)
            {
                if (builtGo != null) builtGo.SetActive(false);
                if (orderedGo != null) orderedGo.SetActive(false);
                builtCenters.Clear(); builtTiles.Clear();
                lastColony = null;
                return;
            }
            var col = ctrl.Colony;
            int built = col.BuiltCampPathCount(), ordered = col.OrderedCampPathCount();
            int worldSig = 17;
            foreach (var bt in col.Board.Tiles)
                if (bt.Building != MainGameBuildingId.None) worldSig = worldSig * 31 + bt.Index * 7 + (int)bt.Building + (bt.RegolithBuried ? 1009 : 0);
            if (col == lastColony && col.CampPathVersion == lastVersion && built == lastBuilt && ordered == lastOrdered && worldSig == lastWorldSig) return;
            lastColony = col; lastVersion = col.CampPathVersion; lastBuilt = built; lastOrdered = ordered; lastWorldSig = worldSig;
            Rebuild(ctrl, col);
        }

        public static bool TryTileCenter(MainGameController ctrl, int tile, out Vector3 c)
        {
            c = default;
            if (ctrl == null || !ctrl.TryGetCell(tile, out Vector2Int cell)) return false;
            c = ColonyTileGrid.CellToWorldOnGround(cell);
            return true;
        }

        /// <summary>Speed multiplier for a walker standing at <paramref name="world"/> (built path = faster).</summary>
        public static float SpeedMultiplierAt(Vector3 world)
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null || ctrl.Colony == null || builtCenters.Count == 0) return 1f;
            if (!ctrl.TryGetExistingTileIndex(world, out int tile)) return 1f;
            var col = ctrl.Colony;
            if (col.HasCampPath(tile)) return MainGameColony.CampPathSpeedMultiplier;
            // On a spur / arm between this tile and a path neighbour: still on paving if close to the connecting line.
            return 1f;
        }

        public static IReadOnlyList<int> BuiltTiles => builtTiles;

        public void ShowStrokePreview(List<Vector3> centers, bool ok)
        {
            ClearStrokePreview();
            if (centers == null || centers.Count == 0) return;
            var mb = new MeshBuilder();
            for (int i = 0; i < centers.Count; i++)
            {
                AddPad(mb, centers[i], HalfWidth * 1.15f);
                if (i > 0) AddStrip(mb, centers[i - 1], centers[i], HalfWidth);
            }
            strokePreviewGo = ApplyMesh(null, "Camp Path Stroke Preview", mb, GradedMaterial());
        }

        public void ClearStrokePreview()
        {
            if (strokePreviewGo != null) Destroy(strokePreviewGo);
            strokePreviewGo = null;
        }

        void Rebuild(MainGameController ctrl, MainGameColony col)
        {
            builtCenters.Clear(); builtTiles.Clear();
            var mouths = FindMouths();
            var builtMesh = new MeshBuilder();
            var orderedMesh = new MeshBuilder();
            var neigh = new List<Vector2Int>(6);
            foreach (var t in col.Board.Tiles)
            {
                bool isBuilt = t.CampPath;
                bool isOrdered = !isBuilt && t.CampPathOrdered;
                if (!isBuilt && !isOrdered) continue;
                if (!TryTileCenter(ctrl, t.Index, out Vector3 c)) continue;
                if (!ctrl.TryGetCell(t.Index, out Vector2Int cell)) continue;
                var mb = isBuilt ? builtMesh : orderedMesh;
                if (isBuilt) { builtCenters.Add(c); builtTiles.Add(t.Index); }
                bool onBuilding = t.Building != MainGameBuildingId.None;
                if (!onBuilding) AddPad(mb, c, HalfWidth * 1.25f);
                // HGW-423: 4-way axis-aligned neighbors only (no diagonal hex triangles), and at most ONE spur to a building at a path end.
                neigh.Clear();
                neigh.Add(new Vector2Int(cell.x + 1, cell.y));
                neigh.Add(new Vector2Int(cell.x - 1, cell.y));
                neigh.Add(new Vector2Int(cell.x, cell.y + 1));
                neigh.Add(new Vector2Int(cell.x, cell.y - 1));
                int pathLinks = 0;
                int bestBldgTile = -1;
                Vector3 bestBldgPos = default;
                float bestBldgDist = float.MaxValue;
                foreach (var nc in neigh)
                {
                    if (!ctrl.TryGetExistingTileAtCell(nc, out int ni) || ni < 0 || ni >= col.Board.Tiles.Count) continue;
                    var nt = col.Board.At(ni);
                    if (!TryTileCenter(ctrl, ni, out Vector3 npos)) continue;
                    bool nPath = nt.CampPath || (!isBuilt && nt.CampPathOrdered);
                    if (nPath)
                    {
                        Vector3 mid = (c + npos) * 0.5f;
                        AddStrip(mb, onBuilding ? Vector3.Lerp(c, npos, 0.3f) : c, mid, HalfWidth);
                        pathLinks++;
                        continue;
                    }
                    if (nt.Building != MainGameBuildingId.None && nt.Building != MainGameBuildingId.PowerCable)
                    {
                        float d = (npos - c).sqrMagnitude;
                        if (d < bestBldgDist) { bestBldgDist = d; bestBldgTile = ni; bestBldgPos = npos; }
                    }
                }
                bool anyLink = pathLinks > 0;
                if (bestBldgTile >= 0 && pathLinks <= 1)
                {
                    var bt = col.Board.At(bestBldgTile);
                    Vector3 target = EntranceTarget(bt, bestBldgPos, c, mouths);
                    AddStrip(mb, onBuilding ? Vector3.Lerp(c, bestBldgPos, 0.3f) : c, target, HalfWidth * 0.95f);
                    anyLink = true;
                }
                if (onBuilding)
                {
                    // Path laid on a building tile: pave the entrance apron in front of its doorway / airlock mouth.
                    Vector3 apron = EntranceTarget(t, c, c, mouths);
                    AddPad(mb, apron, HalfWidth * 1.2f);
                }
                else if (!anyLink) AddPad(mb, c, HalfWidth * 1.4f);
            }
            builtGo = ApplyMesh(builtGo, "Camp Paths Built", builtMesh, PavedMaterial());
            orderedGo = ApplyMesh(orderedGo, "Camp Paths Ordered", orderedMesh, GradedMaterial());
        }

        static List<Transform> FindMouths()
        {
            var list = new List<Transform>();
            foreach (var tr in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (tr.name == MainGameRegolithBurialVisuals.TunnelMouthName) list.Add(tr);
            return list;
        }

        /// <summary>Where a path spur meets a building: the buried airlock tunnel mouth if there is one, else the doorway side.</summary>
        static Vector3 EntranceTarget(MainGameTile bt, Vector3 buildingCenter, Vector3 fromPath, List<Transform> mouths)
        {
            Transform best = null; float bestD = 7f * 7f;
            foreach (var m in mouths)
            {
                if (m == null) continue;
                float d = ColonyTileGrid.HorizontalDistSq(m.position, buildingCenter);
                if (d < bestD) { bestD = d; best = m; }
            }
            if (best != null)
            {
                Vector3 p = best.position;
                // Step just past the mouth so the paving runs into the tunnel threshold.
                Vector3 inward = buildingCenter - p; inward.y = 0f;
                if (inward.sqrMagnitude > 1e-4f) p += inward.normalized * 0.25f;
                p.y = ColonyTileGrid.SampleGroundY(p);
                return p;
            }
            Vector3 dir = fromPath - buildingCenter; dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = Vector3.back;
            Vector3 q = buildingCenter + dir.normalized * 1.15f;
            q.y = ColonyTileGrid.SampleGroundY(q);
            return q;
        }

        // ── mesh helpers ──

        sealed class MeshBuilder
        {
            public readonly List<Vector3> V = new();
            public readonly List<Vector2> Uv = new();
            public readonly List<int> T = new();
        }

        static Vector3 Ground(Vector3 p) { p.y = ColonyTileGrid.SampleGroundY(p) + Lift; return p; }
        static Vector2 UvOf(Vector3 p) => new Vector2(p.x * 0.35f, p.z * 0.35f);

        static void AddPad(MeshBuilder mb, Vector3 c, float radius)
        {
            const int seg = 14;
            int c0 = mb.V.Count;
            Vector3 cc = Ground(c);
            mb.V.Add(cc); mb.Uv.Add(UvOf(cc));
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                Vector3 p = Ground(c + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
                mb.V.Add(p); mb.Uv.Add(UvOf(p));
            }
            for (int i = 0; i < seg; i++)
            {
                mb.T.Add(c0); mb.T.Add(c0 + 1 + i + 1); mb.T.Add(c0 + 1 + i);
            }
        }

        static void AddStrip(MeshBuilder mb, Vector3 a, Vector3 b, float halfWidth)
        {
            Vector3 d = b - a; d.y = 0f;
            float len = d.magnitude;
            if (len < 0.02f) return;
            d /= len;
            Vector3 side = new Vector3(-d.z, 0f, d.x) * halfWidth;
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / 0.45f));
            int start = mb.V.Count;
            for (int i = 0; i <= steps; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / (float)steps);
                Vector3 l = Ground(p - side), r = Ground(p + side);
                mb.V.Add(l); mb.Uv.Add(UvOf(l));
                mb.V.Add(r); mb.Uv.Add(UvOf(r));
            }
            for (int i = 0; i < steps; i++)
            {
                int l0 = start + i * 2, r0 = l0 + 1, l1 = l0 + 2, r1 = l0 + 3;
                mb.T.Add(l0); mb.T.Add(l1); mb.T.Add(r0);
                mb.T.Add(r0); mb.T.Add(l1); mb.T.Add(r1);
            }
        }

        GameObject ApplyMesh(GameObject go, string name, MeshBuilder mb, Material mat)
        {
            if (go == null)
            {
                go = new GameObject(name);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            go.SetActive(true);
            var mesh = new Mesh { name = name };
            if (mb.V.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(mb.V);
            mesh.SetUVs(0, mb.Uv);
            // Keep the lit face upward (single-sided paving).
            float ny = 0f;
            for (int i = 0; i + 2 < mb.T.Count; i += 3)
                ny += Vector3.Cross(mb.V[mb.T[i + 1]] - mb.V[mb.T[i]], mb.V[mb.T[i + 2]] - mb.V[mb.T[i]]).y;
            if (ny < 0f)
                for (int i = 0; i + 2 < mb.T.Count; i += 3) { int tmp = mb.T[i + 1]; mb.T[i + 1] = mb.T[i + 2]; mb.T[i + 2] = tmp; }
            mesh.SetTriangles(mb.T, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            var mf = go.GetComponent<MeshFilter>();
            if (mf.sharedMesh != null) Destroy(mf.sharedMesh);
            mf.sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        // ── materials ──

        Material PavedMaterial()
        {
            if (pavedMat != null) return pavedMat;
            pavedMat = MakePathMaterial("CampPathSinteredStone", paved: true);
            return pavedMat;
        }

        Material GradedMaterial()
        {
            if (gradedMat != null) return gradedMat;
            gradedMat = MakePathMaterial("CampPathGradedOrder", paved: false);
            return gradedMat;
        }

        /// <summary>Hover preview tile shown while the camp path tool is active.</summary>
        public void ShowPreview(Vector3? center, bool ok)
        {
            if (!center.HasValue)
            {
                if (previewGo != null) previewGo.SetActive(false);
                return;
            }
            if (previewGo == null)
            {
                previewGo = new GameObject("Camp Path Preview");
                previewGo.transform.SetParent(transform, false);
                previewGo.AddComponent<MeshFilter>();
                var mr0 = previewGo.AddComponent<MeshRenderer>();
                mr0.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var shader = Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Color");
                previewMat = new Material(shader) { name = "CampPathPreview" };
            }
            var mb = new MeshBuilder();
            AddPad(mb, center.Value, HalfWidth * 1.6f);
            var mesh = new Mesh { name = "CampPathPreview" };
            mesh.SetVertices(mb.V); mesh.SetUVs(0, mb.Uv); mesh.SetTriangles(mb.T, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var mf = previewGo.GetComponent<MeshFilter>();
            if (mf.sharedMesh != null) Destroy(mf.sharedMesh);
            mf.sharedMesh = mesh;
            Color col = ok ? new Color(0.35f, 0.85f, 1f, 1f) : new Color(1f, 0.35f, 0.25f, 1f);
            if (previewMat.HasProperty("_UnlitColor")) previewMat.SetColor("_UnlitColor", col);
            if (previewMat.HasProperty("_BaseColor")) previewMat.SetColor("_BaseColor", col);
            if (previewMat.HasProperty("_Color")) previewMat.SetColor("_Color", col);
            previewGo.GetComponent<MeshRenderer>().sharedMaterial = previewMat;
            previewGo.SetActive(true);
        }

        static Material MakePathMaterial(string name, bool paved)
        {
            const int S = 256;
            var alb = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = name + "Albedo", wrapMode = TextureWrapMode.Repeat };
            var nrm = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = name + "Normal", wrapMode = TextureWrapMode.Repeat };
            var h = new float[S, S];
            var cols = new Color[S * S];
            // Compacted, sintered regolith pavers: darker rust base, fused stone plates with thin joints, wheel / boot wear.
            Color baseCol = paved ? new Color(0.60f, 0.42f, 0.28f) : new Color(0.66f, 0.47f, 0.29f);
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float fx = x / (float)S, fy = y / (float)S;
                float n = Mathf.PerlinNoise(fx * 9f + 3.1f, fy * 9f + 7.7f) * 0.6f + Mathf.PerlinNoise(fx * 31f, fy * 31f) * 0.4f;
                float joint = 0f;
                if (paved)
                {
                    // Staggered sintered slabs ~0.5 m.
                    float row = fy * 6f;
                    int ri = Mathf.FloorToInt(row);
                    float col = fx * 6f + (ri % 2) * 0.5f;
                    float jx = Mathf.Abs(col - Mathf.Round(col));
                    float jy = Mathf.Abs(row - Mathf.Round(row));
                    joint = Mathf.Clamp01(1f - Mathf.Min(jx, jy) / 0.06f);
                }
                float shade = 0.82f + n * 0.32f - joint * 0.28f;
                Color c = baseCol * shade;
                c.a = 1f;
                cols[y * S + x] = c;
                h[x, y] = n * 0.6f - joint * 0.5f;
            }
            alb.SetPixels(cols); alb.Apply(true);
            var nc = new Color[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float hl = h[(x - 1 + S) % S, y], hr = h[(x + 1) % S, y];
                float hd = h[x, (y - 1 + S) % S], hu = h[x, (y + 1) % S];
                Vector3 nn = new Vector3((hl - hr) * 2.2f, (hd - hu) * 2.2f, 1f).normalized;
                nc[y * S + x] = new Color(nn.x * 0.5f + 0.5f, nn.y * 0.5f + 0.5f, nn.z * 0.5f + 0.5f, 1f);
            }
            nrm.SetPixels(nc); nrm.Apply(true);
            var m = GameDevTV.RTS.Utilities.TTShader.CreateLit(name);
            if (m == null) return ColonyBuildingFmvVisuals.GetSharedRegolithMaterial();
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", alb);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", alb);
            if (m.HasProperty("_NormalMap")) { m.SetTexture("_NormalMap", nrm); m.EnableKeyword("_NORMALMAP"); m.EnableKeyword("_NORMALMAP_TANGENT_SPACE"); }
            if (m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", nrm);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", paved ? 0.12f : 0.05f);
            return m;
        }
    }
}
