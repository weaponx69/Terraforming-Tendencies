using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.Utilities
{
    using GameDevTV.RTS.Units;
    /// <summary>
    /// HGW-177 (Brian t795u, 2026-12-17): buildings on a slope get a level regolith berm like the Starship's landing pad.
    /// The building's base is lifted to the highest bare terrain under its footprint (so the uphill side is not buried),
    /// and a flat regolith top with a graded skirt runs down into the downhill terrain (so no edge floats).
    /// The berm is a child of the building (demolished with it), has no collider, and is excluded from
    /// SeatVisualsOnGround so re-seating never lifts the building onto its own berm.
    /// </summary>
    public static class BuildingSlopeBerm
    {
        public const string BermName = "Slope Leveling Berm";
        /// <summary>Footprint height difference (world units) below which the ground counts as flat: no berm.</summary>
        public const float MinSlope = 0.15f;
        const float GroundPad = 0.04f;
        const int Ring = 48;
        static Material bermMat;

        public static bool IsBerm(Transform t)
        {
            if (ColonyBuildingFmvVisuals.IsDressing(t)) return true;
            for (; t != null; t = t.parent)
                if (t.name == BermName) return true;
            return false;
        }

        public static void Apply(BaseBuilding building)
        {
            if (building == null || !MainGameController.IsActive) return;
            if (PlanetGenerator.Instance == null) return;
            Transform root = building.transform;
            Remove(root);
            string n = building.ResolvedBuildingSO != null ? building.ResolvedBuildingSO.Name : root.name;
            if (root.name == "MainGameCommandPost" || n == "Command Post") return; // Starship has its own landing pad
            if (MainGamePowerCableVisuals.IsPowerCableBuilding(building)) return;
            var job = building.GetComponent<MainGameConstruction>();
            if (job != null && !job.IsFinished) return; // sites under construction keep the scaffold only

            // Visible footprint and base of the building itself. Only parts that reach the base count, so tall
            // masts, blades and antennas do not widen the pad.
            var rends = new List<Renderer>();
            float lowest = float.PositiveInfinity;
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (r == null || !r.enabled || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                if (r.GetComponentInParent<Canvas>() != null || IsBerm(r.transform)) continue;
                rends.Add(r);
                lowest = Mathf.Min(lowest, r.bounds.min.y);
            }
            if (rends.Count == 0) return;
            float baseY = lowest;
            Bounds b = default; bool any = false;
            foreach (var r in rends)
            {
                if (r.bounds.min.y > lowest + 0.6f) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
// Rounded-rectangle pad sized to the base itself (+ small margin): covers square base corners
            // (e.g. the Kilopower plate) without the oversized circle a corner-covering ellipse would need.
            float hx = Mathf.Clamp(b.extents.x + 0.25f, 0.8f, 2.8f);
            float hz = Mathf.Clamp(b.extents.z + 0.25f, 0.8f, 2.8f);
            float cr = Mathf.Min(0.7f, Mathf.Min(hx, hz) * 0.5f);
            Vector3 c = new Vector3(b.center.x, 0f, b.center.z);

            // Bare terrain over the footprint.
            float hi = float.NegativeInfinity, lo = float.PositiveInfinity;
            for (int ix = -2; ix <= 2; ix++)
                for (int iz = -2; iz <= 2; iz++)
                {
                    float g = Terrain(c + new Vector3((hx - 0.1f) * ix / 2f, 0f, (hz - 0.1f) * iz / 2f));
                    if (float.IsNaN(g)) return;
                    hi = Mathf.Max(hi, g); lo = Mathf.Min(lo, g);
                }
            if (hi - lo < MinSlope) return;

            // Level the building on the highest ground under its footprint.
            float wantBase = hi + GroundPad;
            if (wantBase - baseY > 0.005f)
            {
                root.position += Vector3.up * (wantBase - baseY);
                baseY = wantBase;
            }
            float topY = baseY - 0.015f;

            var edge = new Vector3[Ring];
            var outer = new Vector3[Ring];
            for (int i = 0; i < Ring; i++)
            {
                float th = i * Mathf.PI * 2f / Ring;
                float cs = Mathf.Cos(th), sn = Mathf.Sin(th);
                // Point where the ray from the centre along (cs, sn) leaves the rounded rectangle.
                float ax = Mathf.Abs(cs), az = Mathf.Abs(sn);
                float t = Mathf.Min(ax > 1e-5f ? hx / ax : 1e9f, az > 1e-5f ? hz / az : 1e9f);
                Vector2 d2 = new Vector2(cs, sn);
                Vector2 pe = d2 * t;
                Vector2 nOut = Mathf.Abs(pe.x) >= hx - 1e-4f ? new Vector2(Mathf.Sign(pe.x), 0f) : new Vector2(0f, Mathf.Sign(pe.y));
                float ix = hx - cr, iz = hz - cr;
                if (Mathf.Abs(pe.x) > ix && Mathf.Abs(pe.y) > iz)
                {
                    Vector2 cc = new Vector2(Mathf.Sign(pe.x) * ix, Mathf.Sign(pe.y) * iz);
                    float bq = Vector2.Dot(cc, d2);
                    float disc = bq * bq - cc.sqrMagnitude + cr * cr;
                    t = bq + Mathf.Sqrt(Mathf.Max(0f, disc));
                    pe = d2 * t;
                    nOut = (pe - cc).normalized;
                }
                Vector3 e = c + new Vector3(pe.x, 0f, pe.y);
                float gE = Terrain(e);
                float fill = float.IsNaN(gE) ? 0f : Mathf.Max(0f, topY - gE);
                float w = Mathf.Clamp(fill * 1.6f + 0.3f, 0.35f, 1.6f);
                Vector3 o = e + new Vector3(nOut.x, 0f, nOut.y) * w;
                float gO = Terrain(o);
                // Toe ends below the terrain so the graded skirt always runs into the ground (no exposed wall).
                float yOut = float.IsNaN(gO) ? topY - 0.3f : Mathf.Min(topY - 0.04f, gO - 0.35f);
                edge[i] = new Vector3(e.x, topY, e.z);
                outer[i] = new Vector3(o.x, yOut, o.z);
            }

            var v = new List<Vector3>(); var nn = new List<Vector3>(); var tri = new List<int>();
            void Tri(Vector3 a, Vector3 bb, Vector3 cc, Vector3 want)
            {
                Vector3 fn = Vector3.Cross(bb - a, cc - a);
                if (Vector3.Dot(fn, want) < 0f) { (bb, cc) = (cc, bb); fn = -fn; }
                fn.Normalize();
                int i0 = v.Count; v.Add(a); v.Add(bb); v.Add(cc); nn.Add(fn); nn.Add(fn); nn.Add(fn);
                tri.Add(i0); tri.Add(i0 + 1); tri.Add(i0 + 2);
            }
            Vector3 centre = new Vector3(c.x, topY, c.z);
            for (int i = 0; i < Ring; i++)
            {
                int j = (i + 1) % Ring;
                Tri(centre, edge[i], edge[j], Vector3.up);
                Vector3 mid = (edge[i] + edge[j] + outer[i] + outer[j]) * 0.25f;
                Vector3 outward = new Vector3(mid.x - c.x, 0f, mid.z - c.z).normalized;
                Vector3 want = outward * 0.4f + Vector3.up;
                Tri(edge[i], outer[i], outer[j], want);
                Tri(edge[i], outer[j], edge[j], want);
            }
            for (int i = 0; i < v.Count; i++)
            {
                v[i] = root.InverseTransformPoint(v[i]);
                nn[i] = root.InverseTransformDirection(nn[i]).normalized;
            }
            var uvs = new Vector2[v.Count];
            for (int i = 0; i < v.Count; i++) uvs[i] = new Vector2(v[i].x * 0.28f, v[i].z * 0.28f);
            var mesh = new Mesh { name = "SlopeLevelingBerm" };
            mesh.SetVertices(v); mesh.SetNormals(nn); mesh.SetUVs(0, uvs); mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds(); mesh.RecalculateTangents();
            var go = new GameObject(BermName);
            go.layer = root.gameObject.layer;
            go.transform.SetParent(root, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            var regMat = GameDevTV.RTS.Units.ColonyBuildingFmvVisuals.GetSharedRegolithMaterial();
            if (regMat != null) bermMat = regMat;
            else if (bermMat == null)
            {
                bermMat = TTShader.CreateLit("SlopeBermRegolith");
                if (bermMat == null) bermMat = new Material(TTShader.Unlit());
                var col = new Color(0.50f, 0.33f, 0.22f);
                if (bermMat.HasProperty("_UnlitColor")) bermMat.SetColor("_UnlitColor", col);
                else if (bermMat.HasProperty("_BaseColor")) bermMat.SetColor("_BaseColor", col);
                if (bermMat.HasProperty("_Color")) bermMat.SetColor("_Color", col);
                if (bermMat.HasProperty("_Smoothness")) bermMat.SetFloat("_Smoothness", 0.05f);
            }
            mr.sharedMaterial = bermMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static float Terrain(Vector3 p) => ColonyTileGrid.SampleTerrainY(p);

        static void Remove(Transform root)
        {
            var old = root.Find(BermName);
            if (old == null) return;
            old.gameObject.SetActive(false);
            old.SetParent(null, false);
            if (Application.isPlaying) Object.Destroy(old.gameObject); else Object.DestroyImmediate(old.gameObject);
        }
    }
}
