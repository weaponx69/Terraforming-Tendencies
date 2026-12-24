using System.Collections.Generic;
using GameDevTV.RTS.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Volunteer build look (Brian t64u, 2026-12-05; t114u: no rising building). Visual only: nothing here is read by the sim.
    /// While a MainGame building is under construction its real meshes stay hidden and only the black scaffold
    /// plus this material pile are shown. The pile sits on the Command Post side and shrinks as material is used.
    /// At 100% the construction job swaps in the finished building and removes this object. The colonist dots
    /// read <see cref="TryGetSite"/> to haul from the pile. Also owns the shared prop meshes/materials the
    /// colonists carry (crate, panel, torch, spark).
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
        readonly List<Renderer> pileParts = new();
        float target;
        float shown;
        float applied = -1f;
        bool hasTarget;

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
            if (!hasTarget) return;
            float gap = target - shown;
            if (Mathf.Abs(gap) > 0.0001f)
                shown = Mathf.MoveTowards(shown, target, Mathf.Max(0.03f, Mathf.Abs(gap) * 2f) * Time.unscaledDeltaTime);
            if (Mathf.Abs(shown - applied) < 0.002f) return;
            Apply(shown);
        }

        void Apply(float p)
        {
            applied = p;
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
            // World-aligned, unit-scale, so the pile sizes are plain game units.
            transform.rotation = Quaternion.identity;
            Vector3 ls = building.lossyScale;
            float sc = Mathf.Abs(ls.x) > 1e-4f ? 1f / ls.x : 1f;
            transform.localScale = Vector3.one * sc;

            float gy = GroundAt(center, center.y);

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
            pile = KeepOffCrewLift(pile, center, dir, dist); // HGW-179: never on the crew lift or its walk-off path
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

        // HGW-179 (Brian t802u): exclusion zone round the Starship crew lift, ship metres. The lift tower sits at
        // x 0, z -5.7 (half 0.9); colonists step off at z -7.6 and wait / gather in the door rows out to about z -11,
        // x -2.6..+2.6. Margins cover the pile's own size (about 0.6 m).
        const float LiftZoneHalfX = 3.8f, LiftZoneZMin = -12.5f, LiftZoneZMax = -3.2f;

        /// <summary>
        /// HGW-179: the pile is placed on the Command Post side of its site, so for sites on the crew-lift side it could
        /// land on the lift tower or the walk-off path in front of it. If it does, slide it sideways (along the ship's
        /// axis) to just outside the lift zone, on the side toward its own site, staying off the hull and lift tower.
        /// </summary>
        static bool InLiftZone(float x, float z) => Mathf.Abs(x) < LiftZoneHalfX && z > LiftZoneZMin && z < LiftZoneZMax;

        static Vector3 KeepOffCrewLift(Vector3 pile, Vector3 center, Vector3 dir, float dist)
        {
            if (!GameDevTV.RTS.Units.StarshipCommandPostMesh.UseStarship || commandPost == null) return pile;
            var cp = commandPost;
            Vector3 o = GameDevTV.RTS.Units.StarshipCommandPostMesh.SurveyTestShipPoint(cp, 0f, 0f);
            Vector3 ax = GameDevTV.RTS.Units.StarshipCommandPostMesh.SurveyTestShipPoint(cp, 1f, 0f) - o;
            Vector3 az = GameDevTV.RTS.Units.StarshipCommandPostMesh.SurveyTestShipPoint(cp, 0f, 1f) - o;
            float w2 = ax.sqrMagnitude;
            if (w2 < 1e-6f || az.sqrMagnitude < 1e-6f) return pile;
            Vector3 d = pile - o; d.y = 0f;
            float px = Vector3.Dot(d, ax) / w2, pz = Vector3.Dot(d, az) / az.sqrMagnitude;
            if (!InLiftZone(px, pz)) return pile;
            // Sites on the lift side stand outside the old airbag-lobe keep-out (6.9 m), so beside the tower, past about
            // 5.3 m off the hull axis, is open ground.
            System.Func<float, float, bool> onShip = (x, z) =>
                GameDevTV.RTS.Units.StarshipCommandPostMesh.InsideHull(cp, o + ax * x + az * z, 0.6f)
                || (Mathf.Abs(x) <= 2.2f && z <= -3.6f && z >= -7.6f);
            Vector3 ds = center - o; ds.y = 0f;
            float sx = Vector3.Dot(ds, ax) / w2;
            float first = sx < 0f ? -1f : sx > 0f ? 1f : (px < 0f ? -1f : 1f);
            for (int pass = 0; pass < 2; pass++)
            {
                float side = pass == 0 ? first : -first;
                for (int step = 0; step < 6; step++)
                {
                    float nx = side * (LiftZoneHalfX + 0.3f + step * 0.8f);
                    Vector3 w = o + ax * nx + az * pz;
                    w.y = pile.y;
                    if (onShip(nx, pz) || InLiftZone(nx, pz)) continue;
                    Vector3 toSite = w - center; toSite.y = 0f;
                    if (toSite.magnitude < 1.8f) continue; // keep it outside the scaffold
                    return w;
                }
            }
            // Last resort: spiral out from the old spot to the nearest clear ground off the lift zone and the ship.
            Vector2 best = Vector2.zero; float bestD = float.MaxValue;
            for (int ring = 1; ring <= 16; ring++)
            {
                float rr = ring * 0.6f;
                for (int k = 0; k < 24; k++)
                {
                    float a = k * Mathf.PI * 2f / 24f;
                    float qx = px + Mathf.Cos(a) * rr, qz = pz + Mathf.Sin(a) * rr;
                    if (InLiftZone(qx, qz) || onShip(qx, qz)) continue;
                    Vector3 w = o + ax * qx + az * qz;
                    Vector3 toSite = w - center; toSite.y = 0f;
                    if (toSite.magnitude < 1.8f) continue;
                    float dd = (w - pile).sqrMagnitude + (center - w).sqrMagnitude * 0.05f;
                    if (dd < bestD) { bestD = dd; best = new Vector2(qx, qz); }
                }
                if (bestD < float.MaxValue) break;
            }
            if (bestD < float.MaxValue) { Vector3 w = o + ax * best.x + az * best.y; w.y = pile.y; return w; }
            return pile;
        }

        static float GroundAt(Vector3 p, float fallback)
        {
            float g = ColonyTileGrid.SampleGroundY(p);
            return Mathf.Abs(g - fallback) > 1.5f ? fallback : g;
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
                var sh = Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
                sparkMat = new Material(sh) { name = "BuildProp_Spark", enableInstancing = true };
                var c = new Color(2.2f, 1.6f, 0.7f);
                if (sparkMat.HasProperty("_UnlitColor")) sparkMat.SetColor("_UnlitColor", c);
                else if (sparkMat.HasProperty("_BaseColor")) sparkMat.SetColor("_BaseColor", c);
                if (sparkMat.HasProperty("_Color")) sparkMat.SetColor("_Color", c);
            }
        }

        static Material Lit(string name, Color c, float metal, float smooth)
        {
            var sh = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            var m = new Material(sh) { name = name, enableInstancing = true };
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            return m;
        }
    }
}
