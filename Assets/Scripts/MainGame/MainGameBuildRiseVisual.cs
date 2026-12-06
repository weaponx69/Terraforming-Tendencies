using System.Collections.Generic;
using GameDevTV.RTS.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Volunteer build look (Brian t64u, 2026-12-05). Visual only: nothing here is read by the sim.
    /// While a MainGame building is under construction its real meshes stay hidden (as before). This adds,
    /// under the building, a "BuildRise" child: a steel footprint frame, a material pile on the side facing the
    /// Command Post (the stack shrinks as material is used), and copies of the building meshes (no colliders)
    /// that appear part by part from the bottom up and rise with the EXISTING build progress
    /// (<see cref="MainGameConstruction"/> Target01). At 100% the construction job swaps in the real building
    /// and removes this object. The colonist dots read <see cref="TryGetSite"/> to haul from the pile.
    /// Also owns the shared prop meshes/materials the colonists carry (crate, panel, torch, spark).
    /// </summary>
    public sealed class MainGameBuildRiseVisual : MonoBehaviour
    {
        public const string ObjectName = "BuildRise";

        static readonly Dictionary<int, MainGameBuildRiseVisual> ByTile = new();
        static Mesh boxMesh;
        static Material crateMat, panelMat, bandMat, frameMat, toolMat, sparkMat;
        static Transform commandPost;

        int tile = -1;
        Vector3 center;
        Vector3 pile;
        Transform riseRoot;
        readonly List<Renderer> proxies = new();
        readonly List<float> revealAt = new();
        readonly List<Renderer> pileParts = new();
        float target;
        float shown;
        float applied = -1f;
        bool hasTarget;
        bool shadowsOn;

        // ── Shared prop assets ──
        public static Mesh BoxMesh { get { EnsureAssets(); return boxMesh; } }
        public static Material CrateMaterial { get { EnsureAssets(); return crateMat; } }
        public static Material PanelMaterial { get { EnsureAssets(); return panelMat; } }
        public static Material BandMaterial { get { EnsureAssets(); return bandMat; } }
        public static Material ToolMaterial { get { EnsureAssets(); return toolMat; } }
        public static Material SparkMaterial { get { EnsureAssets(); return sparkMat; } }

        /// <summary>Site under construction at <paramref name="tile"/>: centre and the pile spot (ground level).</summary>
        public static bool TryGetSite(int tile, out Vector3 siteCenter, out Vector3 pilePoint)
        {
            if (ByTile.TryGetValue(tile, out var v) && v != null)
            {
                siteCenter = v.center;
                pilePoint = v.pile;
                return true;
            }
            siteCenter = pilePoint = Vector3.zero;
            return false;
        }

        public static MainGameBuildRiseVisual Ensure(Transform building, int tile, List<Renderer> parts)
        {
            if (building == null) return null;
            var existing = building.Find(ObjectName);
            if (existing != null && existing.TryGetComponent(out MainGameBuildRiseVisual old)) return old;
            var go = new GameObject(ObjectName) { layer = 2 };
            go.transform.SetParent(building, false);
            var v = go.AddComponent<MainGameBuildRiseVisual>();
            v.Build(building, tile, parts);
            return v;
        }

        /// <summary>Remove the build look now (detached first so same-frame renderer scans don't see it).</summary>
        public static void Clear(Transform building)
        {
            if (building == null) return;
            var existing = building.Find(ObjectName);
            if (existing == null) return;
            if (existing.TryGetComponent(out MainGameBuildRiseVisual v)) v.Unregister();
            existing.gameObject.SetActive(false);
            existing.SetParent(null, false);
            Destroy(existing.gameObject);
        }

        /// <summary>The construction job's progress (0..1), same value that drives the finish.</summary>
        public void SetTarget(float progress01)
        {
            progress01 = Mathf.Clamp01(progress01);
            if (!hasTarget)
            {
                hasTarget = true;
                shown = progress01;
            }
            target = progress01;
        }

        void Unregister()
        {
            if (tile >= 0 && ByTile.TryGetValue(tile, out var v) && v == this) ByTile.Remove(tile);
        }

        void OnDestroy() => Unregister();

        void Update()
        {
            if (!hasTarget || riseRoot == null) return;
            float gap = target - shown;
            if (Mathf.Abs(gap) > 0.0001f)
                shown = Mathf.MoveTowards(shown, target, Mathf.Max(0.03f, Mathf.Abs(gap) * 2f) * Time.unscaledDeltaTime);
            if (Mathf.Abs(shown - applied) < 0.002f) return;
            Apply(shown);
        }

        void Apply(float p)
        {
            applied = p;
            float u = Mathf.Clamp01((p - 0.04f) / 0.96f);
            float s = Mathf.Lerp(0.08f, 1f, u * u * (3f - 2f * u));
            riseRoot.localScale = new Vector3(1f, s, 1f);
            bool shadows = p > 0.85f;
            bool shadowFlip = shadows != shadowsOn;
            shadowsOn = shadows;
            for (int i = 0; i < proxies.Count; i++)
            {
                var r = proxies[i];
                if (r == null) continue;
                bool on = p >= revealAt[i];
                if (r.enabled != on) r.enabled = on;
                if (shadowFlip) r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            int keep = p >= 0.97f ? 0 : Mathf.Max(1, Mathf.CeilToInt((1f - p) * pileParts.Count));
            for (int i = 0; i < pileParts.Count; i++)
            {
                var r = pileParts[i];
                if (r != null && r.enabled != (i < keep)) r.enabled = i < keep;
            }
        }

        void Build(Transform building, int siteTile, List<Renderer> parts)
        {
            EnsureAssets();
            tile = siteTile;
            center = building.position;
            // World-aligned, unit-scale frame so the frame and pile sizes are plain game units.
            transform.rotation = Quaternion.identity;
            Vector3 ls = building.lossyScale;
            float sc = Mathf.Abs(ls.x) > 1e-4f ? 1f / ls.x : 1f;
            transform.localScale = Vector3.one * sc;

            // Mesh copies (LOD0 only), ordered bottom to top.
            HashSet<Renderer> skip = null;
            var lg = building.GetComponentInChildren<LODGroup>(true);
            if (lg != null)
            {
                var lods = lg.GetLODs();
                skip = new HashSet<Renderer>();
                for (int l = 1; l < lods.Length; l++)
                    foreach (var r in lods[l].renderers)
                        if (r != null) skip.Add(r);
            }
            var src = new List<(Renderer r, Mesh m, float minY)>();
            bool any = false;
            Bounds all = new Bounds(center, Vector3.zero);
            if (parts != null)
            {
                foreach (var r in parts)
                {
                    if (r == null || !(r is MeshRenderer) || (skip != null && skip.Contains(r))) continue;
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    Bounds wb = WorldBounds(mf.sharedMesh.bounds, r.transform.localToWorldMatrix);
                    if (!any) { all = wb; any = true; } else all.Encapsulate(wb);
                    src.Add((r, mf.sharedMesh, wb.min.y));
                }
            }
            src.Sort((a, b) => a.minY.CompareTo(b.minY));
            float baseY = any ? all.min.y : center.y;
            var rootGo = new GameObject("RiseMeshes") { layer = 2 };
            riseRoot = rootGo.transform;
            riseRoot.SetParent(transform, false);
            riseRoot.position = new Vector3(center.x, baseY, center.z);
            int n = src.Count;
            for (int k = 0; k < n; k++)
            {
                var (r, mesh, _) = src[k];
                var pgo = new GameObject("Rise_" + k) { layer = 2 };
                var pt = pgo.transform;
                pt.SetParent(r.transform, false);
                pt.SetParent(riseRoot, true);
                pgo.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = pgo.AddComponent<MeshRenderer>();
                mr.sharedMaterials = r.sharedMaterials;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.lightProbeUsage = LightProbeUsage.Off;
                mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                mr.enabled = false;
                proxies.Add(mr);
                revealAt.Add(0.06f + 0.7f * k / Mathf.Max(1, n));
            }

            // Footprint frame: four low steel beams with corner posts.
            float gy = GroundAt(center, center.y);
            float ex = any ? Mathf.Clamp(all.extents.x, 0.6f, 1.8f) : 1.4f;
            float ez = any ? Mathf.Clamp(all.extents.z, 0.6f, 1.8f) : 1.4f;
            Vector3 c = new Vector3(any ? all.center.x : center.x, gy, any ? all.center.z : center.z);
            const float beam = 0.07f;
            MakeBox(transform, c + new Vector3(0f, 0.035f, ez), new Vector3(ex * 2f, beam, beam), frameMat);
            MakeBox(transform, c + new Vector3(0f, 0.035f, -ez), new Vector3(ex * 2f, beam, beam), frameMat);
            MakeBox(transform, c + new Vector3(ex, 0.035f, 0f), new Vector3(beam, beam, ez * 2f), frameMat);
            MakeBox(transform, c + new Vector3(-ex, 0.035f, 0f), new Vector3(beam, beam, ez * 2f), frameMat);
            for (int i = 0; i < 4; i++)
            {
                float x = (i & 1) == 0 ? -ex : ex, z = (i & 2) == 0 ? -ez : ez;
                MakeBox(transform, c + new Vector3(x, 0.14f, z), new Vector3(0.09f, 0.28f, 0.09f), bandMat);
            }

            // Material pile on the Command Post side, outside the scaffold (reach 1.85).
            if (commandPost == null)
            {
                var cp = GameObject.Find("MainGameCommandPost");
                if (cp == null)
                    foreach (var bb in FindObjectsByType<GameDevTV.RTS.Units.BaseBuilding>(FindObjectsSortMode.None))
                        if (bb != null && bb.BuildingSO != null && bb.BuildingSO.Name.IndexOf("Command Post", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            cp = bb.gameObject; // renamed "Command Post #1" in play
                            break;
                        }
                commandPost = cp != null ? cp.transform : null;
            }
            Vector3 dir;
            float dcp = 0f;
            if (commandPost != null)
            {
                dir = commandPost.position - center;
                dir.y = 0f;
                dcp = dir.magnitude;
            }
            else dir = Vector3.zero;
            if (dir.sqrMagnitude < 0.01f)
            {
                float a = (siteTile * 0.618f % 1f) * Mathf.PI * 2f;
                dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                dcp = 0f;
            }
            else dir /= dcp;
            float dist = Mathf.Clamp(dcp - 2.2f, 2.8f, 6f);
            pile = center + dir * dist;
            pile.y = GroundAt(pile, gy);
            var pileRoot = new GameObject("Pile") { layer = 2 }.transform;
            pileRoot.SetParent(transform, false);
            pileRoot.position = pile;
            pileRoot.rotation = Quaternion.LookRotation(dir, Vector3.up);
            // Listed top-first so the top of the stack goes first as material is used.
            pileParts.Add(MakeBox(pileRoot, pile + pileRoot.rotation * new Vector3(0f, 0.3f, 0.01f), new Vector3(0.2f, 0.2f, 0.2f), bandMat, pileRoot.rotation));
            pileParts.Add(MakeBox(pileRoot, pile + pileRoot.rotation * new Vector3(0f, 0.1f, 0.22f), new Vector3(0.36f, 0.2f, 0.06f), panelMat, pileRoot.rotation));
            pileParts.Add(MakeBox(pileRoot, pile + pileRoot.rotation * new Vector3(0.12f, 0.1f, 0.02f), new Vector3(0.2f, 0.2f, 0.2f), crateMat, pileRoot.rotation));
            pileParts.Add(MakeBox(pileRoot, pile + pileRoot.rotation * new Vector3(-0.12f, 0.1f, 0f), new Vector3(0.2f, 0.2f, 0.2f), crateMat, pileRoot.rotation));

            if (tile >= 0) ByTile[tile] = this;
        }

        static float GroundAt(Vector3 p, float fallback)
        {
            float g = ColonyTileGrid.SampleGroundY(p);
            return Mathf.Abs(g - fallback) > 1.5f ? fallback : g;
        }

        static Bounds WorldBounds(Bounds b, Matrix4x4 m)
        {
            Vector3 c = b.center, e = b.extents;
            var wb = new Bounds(m.MultiplyPoint3x4(c + new Vector3(-e.x, -e.y, -e.z)), Vector3.zero);
            for (int i = 1; i < 8; i++)
            {
                var corner = c + new Vector3((i & 1) != 0 ? e.x : -e.x, (i & 2) != 0 ? e.y : -e.y, (i & 4) != 0 ? e.z : -e.z);
                wb.Encapsulate(m.MultiplyPoint3x4(corner));
            }
            return wb;
        }

        static Renderer MakeBox(Transform parent, Vector3 worldPos, Vector3 size, Material mat) =>
            MakeBox(parent, worldPos, size, mat, Quaternion.identity);

        static Renderer MakeBox(Transform parent, Vector3 worldPos, Vector3 size, Material mat, Quaternion rot)
        {
            var go = new GameObject("BuildProp") { layer = 2 };
            var t = go.transform;
            t.SetParent(parent, false);
            t.position = worldPos;
            t.rotation = rot;
            Vector3 pl = parent.lossyScale;
            t.localScale = new Vector3(size.x / Mathf.Max(1e-4f, pl.x), size.y / Mathf.Max(1e-4f, pl.y), size.z / Mathf.Max(1e-4f, pl.z));
            go.AddComponent<MeshFilter>().sharedMesh = boxMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return mr;
        }

        static void EnsureAssets()
        {
            if (boxMesh == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                boxMesh = Instantiate(tmp.GetComponent<MeshFilter>().sharedMesh);
                boxMesh.name = "BuildPropBox";
                DestroyImmediate(tmp);
            }
            if (crateMat == null) crateMat = Lit("BuildProp_Crate", new Color(0.11f, 0.17f, 0.32f), 0.2f, 0.35f);
            if (panelMat == null) panelMat = Lit("BuildProp_Panel", new Color(0.22f, 0.36f, 0.58f), 0.6f, 0.7f);
            if (bandMat == null) bandMat = Lit("BuildProp_Band", new Color(0.95f, 0.55f, 0.12f), 0.1f, 0.4f);
            if (frameMat == null) frameMat = Lit("BuildProp_Frame", new Color(0.18f, 0.2f, 0.25f), 0.5f, 0.45f);
            if (toolMat == null) toolMat = Lit("BuildProp_Tool", new Color(0.16f, 0.17f, 0.2f), 0.5f, 0.5f);
            if (sparkMat == null)
            {
                var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
                sparkMat = new Material(sh) { name = "BuildProp_Spark", enableInstancing = true };
                var c = new Color(2.2f, 1.6f, 0.7f);
                if (sparkMat.HasProperty("_BaseColor")) sparkMat.SetColor("_BaseColor", c);
                if (sparkMat.HasProperty("_Color")) sparkMat.SetColor("_Color", c);
            }
        }

        static Material Lit(string name, Color c, float metal, float smooth)
        {
            var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var m = new Material(sh) { name = name, enableInstancing = true };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            return m;
        }
    }
}
