using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using GameDevTV.RTS.Units;

namespace GameDevTV.RTS.Environment
{
    /// <summary>
    /// Visual only: builds one clean, round connector tube between two buildings as a single mesh.
    /// Round 16-sided cross-section, soft ribs, a collar at each building end, and small footings that hold
    /// the tube just above the ground. The centre line is smoothed so the tube bridges dips instead of
    /// following them (no flat or buried stretches). Connections, costs and colliders are not touched.
    /// Two submeshes (hull, supports) on shared materials: no per-tube materials, no shadows.
    /// </summary>
    public static class PressurizedTubeMesh
    {
        public const string HullInflatableMat = "MainGameModels/TubeHullInflatable";
        public const string HullSolidMat = "MainGameModels/TubeHullSolid";
        public const string SupportMat = "MainGameModels/TubeSupport";

        const int Sides = 16;
        const float EndTrim = 1.45f;      // building centre -> collar (keeps the tube off the building body)
        const float Lift = 0.14f;         // gap between ground and the underside of the tube
        const float RingStep = 0.25f;
        const float GroundStep = 0.5f;
        const float RibSpacing = 0.9f;
        const float CollarLen = 0.26f;
        const float FootingSpacing = 1.9f;

        static Material hullInflatable, hullSolid, support;
        static bool matsLooked;

        public static Material HullMaterial(bool solid)
        {
            LoadMats();
            return solid ? hullSolid : hullInflatable;
        }

        static void LoadMats()
        {
            if (matsLooked) return;
            matsLooked = true;
            hullInflatable = Resources.Load<Material>(HullInflatableMat);
            hullSolid = Resources.Load<Material>(HullSolidMat);
            support = Resources.Load<Material>(SupportMat);
            if (hullInflatable == null) hullInflatable = Fallback(new Color(0.86f, 0.9f, 0.93f), 0.1f, 0.35f);
            if (hullSolid == null) hullSolid = Fallback(new Color(0.62f, 0.65f, 0.68f), 0.6f, 0.5f);
            if (support == null) support = Fallback(new Color(0.22f, 0.24f, 0.28f), 0.5f, 0.4f);
        }

        static Material Fallback(Color c, float metallic, float smooth)
        {
            var sh = Shader.Find("HDRP/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            var m = new Material(sh) { color = c, enableInstancing = true };
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            return m;
        }

        /// <summary>Returns the MeshRenderer of the new child object, or null if the tube is too short to draw.</summary>
        public static MeshRenderer Build(Transform parent, Vector3 a, Vector3 b, bool solid) =>
            BuildPath(parent, new[] { a, b }, solid, true, true);

        /// <summary>How far (world units) a tube to the Starship stops off the hull side (Brian t678u).</summary>
        const float ShipSocketGap = 0.12f;
        /// <summary>Highest a tube collar beside the Starship sits, in ship metres (hull bottom is about 0).</summary>
        const float ShipCollarY = 0.5f;
        /// <summary>How far (world units) a tube going round the Starship keeps its waypoints off the ship's footprint.</summary>
        const float ShipRouteClear = 0.75f;
        static readonly List<Vector3> routeVia = new List<Vector3>();

        /// <summary>
        /// Brian t678u (visual only): the path a connector tube between nodes <paramref name="a"/> and <paramref name="b"/>
        /// takes so it never passes through the seated Starship. An end on the Command Post (the ship) stops just outside the
        /// hull or crew lift on the side facing the other building, with no building trim (the collar sits against the ship).
        /// A tube between two buildings whose straight line crosses the ship goes round it (the shortest way). With no
        /// seated ship the path is the straight line, as before. Links, costs and colliders are untouched.
        /// </summary>
        public static List<Vector3> RouteAroundStarship(Transform a, Transform b, out bool trimStart, out bool trimEnd)
        {
            // A Power Cable tile has no building body (only the ground cable), so the tube runs all the way to it
            // instead of stopping short in open ground.
            trimStart = !IsCableTile(a);
            trimEnd = !IsCableTile(b);
            var path = new List<Vector3> { a.position, b.position };
            if (!StarshipCommandPostMesh.UseStarship) return path;
            Transform cp = StarshipCommandPostMesh.FindCommandPost();
            if (cp == null || !StarshipCommandPostMesh.HasSeatedShip(cp)) return path;
            bool aShip = a == cp || a.IsChildOf(cp), bShip = b == cp || b.IsChildOf(cp);
            if (aShip && bShip) return path;
            if (aShip || bShip)
            {
                Vector3 from = aShip ? b.position : a.position, to = aShip ? a.position : b.position;
                Vector3 socket = ShipSocket(cp, from, to);
                // Brian t681u: never into the Raptor bells or the nose cone; round the corner to the hull side instead.
                if (StarshipCommandPostMesh.EndFaceToSide(cp, socket, from, ShipSocketGap, ShipRouteClear, routeVia, out Vector3 side))
                {
                    path.Clear();
                    path.Add(from);
                    path.AddRange(routeVia);
                    path.Add(side);
                    if (aShip) { path.Reverse(); trimStart = false; trimEnd = !IsCableTile(b); }
                    else { trimEnd = false; trimStart = !IsCableTile(a); }
                    return path;
                }
                // Brian t681u: the collar sits low beside the airbags, so in the LOWER DECK & HOLD cutaway (near wall cut
                // open, camera low on that side) the tube ends on the ground in front of the ship, not up in the hold.
                socket = StarshipCommandPostMesh.NoHigherThanShipY(cp, socket, ShipCollarY);
                if (aShip) { path[0] = socket; trimStart = false; }
                else { path[1] = socket; trimEnd = false; }
                return path;
            }
            // A building right beside the hull first steps straight out, so the bend round the ship keeps the whole
            // tube width clear of the hull and the crew lift.
            Vector3 pa = StarshipCommandPostMesh.PushOffHull(cp, a.position, ShipRouteClear);
            Vector3 pb = StarshipCommandPostMesh.PushOffHull(cp, b.position, ShipRouteClear);
            StarshipCommandPostMesh.RouteAroundHullAndLift(cp, pa, pb, routeVia, ShipRouteClear, 0.6f);
            if (routeVia.Count == 0) return path;
            path.Clear();
            path.Add(a.position);
            if ((pa - a.position).sqrMagnitude > 0.01f) path.Add(pa);
            path.AddRange(routeVia);
            if ((pb - b.position).sqrMagnitude > 0.01f) path.Add(pb);
            path.Add(b.position);
            return path;
        }

        static bool IsCableTile(Transform t)
        {
            var bld = t != null ? t.GetComponent<BaseBuilding>() : null;
            return bld != null && GameDevTV.RTS.MainGame.MainGamePowerCableVisuals.IsPowerCableBuilding(bld);
        }

        /// <summary>Walk from <paramref name="from"/> toward the ship point and stop just before the hull / crew lift.</summary>
        static Vector3 ShipSocket(Transform cp, Vector3 from, Vector3 shipPoint)
        {
            Vector3 d = shipPoint - from; d.y = 0f;
            float len = d.magnitude;
            if (len < 0.1f) return from;
            d /= len;
            float margin = ShipSocketGap + 0.05f;
            if (StarshipCommandPostMesh.InsideHullOrLift(cp, from, margin)
                || StarshipCommandPostMesh.InsideVisualFootprint(cp, from, margin)) return from;
            Vector3 last = from;
            for (float s = 0.05f; s <= len; s += 0.05f)
            {
                Vector3 p = from + d * s;
                // Brian t681u: also stop outside the airbag lobes and flaps round the hull, so in the Ship view's
                // LOWER DECK & HOLD cutaway (near wall cut open) the tube ends in front of the ship, not in the hold.
                if (StarshipCommandPostMesh.InsideHullOrLift(cp, p, margin)
                    || StarshipCommandPostMesh.InsideVisualFootprint(cp, p, margin)) return last;
                last = p;
            }
            return last;
        }

        /// <summary>
        /// Round tube along a polyline (Brian t678u: bends so it can go round the Starship). Collars at both ends, a smooth
        /// elbow at each bend. <paramref name="trimStart"/>/<paramref name="trimEnd"/> keep the ends off a building body.
        /// </summary>
        public static MeshRenderer BuildPath(Transform parent, IList<Vector3> path, bool solid, bool trimStart, bool trimEnd)
        {
            LoadMats();
            if (path == null || path.Count < 2) return null;
            float radius = solid ? 0.42f : 0.38f;
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>();
            var hullTris = new List<int>(); var supTris = new List<int>();

            int legs = path.Count - 1;
            int drawn = 0;
            for (int l = 0; l < legs; l++)
            {
                Vector3 a = path[l], b = path[l + 1];
                Vector3 flat = b - a; flat.y = 0f;
                float total = flat.magnitude;
                bool first = l == 0, last = l == legs - 1;
                float tA = 0f, tB = 0f;
                if (legs == 1 && (!trimStart || !trimEnd))
                {
                    // A tube to the Starship's hull side: a building right beside the ship still gets a short stub.
                    float trim = Mathf.Clamp(total - 0.6f, 0f, EndTrim);
                    if (total - trim < 0.2f) return null;
                    tA = trimStart ? trim : 0f; tB = trimEnd ? trim : 0f;
                }
                else if (legs == 1)
                {
                    if (total < 0.5f) return null;
                    float trim = Mathf.Min(EndTrim, (total - 0.6f) * 0.5f);
                    if ((trimStart || trimEnd) && trim < 0.2f) return null;
                    tA = trimStart ? trim : 0f; tB = trimEnd ? trim : 0f;
                }
                else
                {
                    if (first && trimStart) tA = Mathf.Min(EndTrim, total * 0.5f);
                    if (last && trimEnd) tB = Mathf.Min(EndTrim, total * 0.5f);
                }
                if (AppendLeg(verts, norms, uvs, hullTris, supTris, a, b, radius, tA, tB, first, last, !first, !last)) drawn++;
            }
            if (drawn == 0) return null;

            FixWinding(verts, norms, hullTris);
            FixWinding(verts, norms, supTris);

            // to local space of the parent
            var lv = new Vector3[verts.Count]; var ln = new Vector3[verts.Count];
            for (int i = 0; i < lv.Length; i++)
            {
                lv[i] = parent.InverseTransformPoint(verts[i]);
                ln[i] = parent.InverseTransformDirection(norms[i]).normalized;
            }
            var mesh = new Mesh { name = "PressurizedTube" };
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(lv); mesh.SetNormals(ln); mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(hullTris, 0); mesh.SetTriangles(supTris, 1);
            mesh.RecalculateBounds();

            var go = new GameObject("TubeVisual");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { HullMaterial(solid), support };
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return mr;
        }

        /// <summary>One straight leg of a tube: rings, collars at the outer ends, an elbow ball at each bend, footings.</summary>
        static bool AppendLeg(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> hullTris, List<int> supTris,
            Vector3 a, Vector3 b, float radius, float trimA, float trimB, bool collarA, bool collarB, bool elbowA, bool elbowB)
        {
            Vector3 flat = b - a;
            flat.y = 0f;
            float total = flat.magnitude;
            if (total < 0.05f) return false;
            Vector3 u = flat / total;
            float s0 = trimA, s1 = total - trimB, len = s1 - s0;
            if (len < 0.05f) return false;

            // 1) ground samples along the run (a little beyond the ends so the ends blend into the pads)
            int gn = Mathf.Max(2, Mathf.CeilToInt(len / GroundStep) + 1);
            var gy = new float[gn];
            for (int i = 0; i < gn; i++)
            {
                float s = Mathf.Lerp(s0, s1, i / (float)(gn - 1));
                gy[i] = Ground(a, u, s);
            }
            // 2) bridge dips (window max), then smooth, never below the ground
            var top = new float[gn];
            for (int i = 0; i < gn; i++)
            {
                float m = gy[i];
                for (int k = -2; k <= 2; k++) m = Mathf.Max(m, gy[Mathf.Clamp(i + k, 0, gn - 1)]);
                top[i] = m;
            }
            var sm = new float[gn];
            for (int pass = 0; pass < 3; pass++)
            {
                for (int i = 0; i < gn; i++)
                {
                    float sum = 0f; int c = 0;
                    for (int k = -2; k <= 2; k++) { sum += top[Mathf.Clamp(i + k, 0, gn - 1)]; c++; }
                    sm[i] = sum / c;
                }
                System.Array.Copy(sm, top, gn);
            }
            for (int i = 0; i < gn; i++) top[i] = Mathf.Max(top[i], gy[i]);
            float CenterY(float s)
            {
                float f = Mathf.Clamp01((s - s0) / len) * (gn - 1);
                int i0 = Mathf.Min((int)f, gn - 2);
                return Mathf.Lerp(top[i0], top[i0 + 1], f - i0) + Lift + radius;
            }

            // 3) mesh
            Vector3 P(float s) { var p = a + u * s; p.y = CenterY(s); return p; }

            int rings = Mathf.Max(2, Mathf.CeilToInt(len / RingStep) + 1);
            int baseIdx = verts.Count;
            for (int r = 0; r < rings; r++)
            {
                float s = Mathf.Lerp(s0, s1, r / (float)(rings - 1));
                Vector3 c = P(s);
                Vector3 fwd = (P(Mathf.Min(s + 0.1f, s1)) - P(Mathf.Max(s - 0.1f, s0))).normalized;
                if (fwd.sqrMagnitude < 0.5f) fwd = u;
                Vector3 rt = Vector3.Cross(Vector3.up, fwd).normalized;
                Vector3 up = Vector3.Cross(fwd, rt).normalized;
                float rib = Mathf.Abs(Mathf.Repeat(s - s0, RibSpacing) / RibSpacing - 0.5f) * 2f; // 1 at rib, 0 between
                rib = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((rib - 0.75f) * 4f));
                float rr = radius * (1f + 0.07f * rib);
                for (int k = 0; k <= Sides; k++)
                {
                    float ang = k / (float)Sides * Mathf.PI * 2f;
                    Vector3 n = rt * Mathf.Cos(ang) + up * Mathf.Sin(ang);
                    verts.Add(c + n * rr); norms.Add(n); uvs.Add(new Vector2(k / (float)Sides, s));
                }
            }
            for (int r = 0; r < rings - 1; r++)
                for (int k = 0; k < Sides; k++)
                {
                    int i0 = baseIdx + r * (Sides + 1) + k, i1 = i0 + 1, i2 = i0 + Sides + 1, i3 = i2 + 1;
                    hullTris.Add(i0); hullTris.Add(i2); hullTris.Add(i1);
                    hullTris.Add(i1); hullTris.Add(i2); hullTris.Add(i3);
                }

            // collars at the outer ends (support material), with a flat cap against the building / ship
            if (collarA) AddCollar(verts, norms, uvs, supTris, P(s0), u, radius * 1.22f, CollarLen);
            if (collarB) AddCollar(verts, norms, uvs, supTris, P(s1), -u, radius * 1.22f, CollarLen);
            // elbows at bends (hull material), so the legs join without a gap
            if (elbowA) AddBall(verts, norms, uvs, hullTris, P(s0), radius * 1.04f);
            if (elbowB) AddBall(verts, norms, uvs, hullTris, P(s1), radius * 1.04f);

            // footings
            int feet = Mathf.Max(1, Mathf.FloorToInt(len / FootingSpacing));
            for (int f = 0; f < feet; f++)
            {
                float s = Mathf.Lerp(s0, s1, (f + 0.5f) / feet);
                float g = Ground(a, u, s);
                Vector3 c = P(s);
                AddFooting(verts, norms, uvs, supTris, new Vector3(c.x, g - 0.06f, c.z), c.y - radius * 0.7f);
            }
            return true;
        }

        /// <summary>Smooth ball (elbow joint) at a bend.</summary>
        static void AddBall(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> tris, Vector3 c, float r)
        {
            const int Lat = 8;
            int b0 = v.Count;
            for (int i = 0; i <= Lat; i++)
            {
                float th = i / (float)Lat * Mathf.PI;
                for (int k = 0; k <= Sides; k++)
                {
                    float ph = k / (float)Sides * Mathf.PI * 2f;
                    var d = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    v.Add(c + d * r); n.Add(d); uv.Add(new Vector2(k / (float)Sides, i / (float)Lat));
                }
            }
            for (int i = 0; i < Lat; i++)
                for (int k = 0; k < Sides; k++)
                {
                    int i0 = b0 + i * (Sides + 1) + k, i1 = i0 + 1, i2 = i0 + Sides + 1, i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
        }

        /// <summary>Flip any triangle whose face normal disagrees with its vertex normals, so every face points outward.</summary>
        static void FixWinding(List<Vector3> v, List<Vector3> n, List<int> tris)
        {
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                Vector3 a = v[tris[i]], b = v[tris[i + 1]], c = v[tris[i + 2]];
                Vector3 face = Vector3.Cross(b - a, c - a);
                Vector3 vn = n[tris[i]] + n[tris[i + 1]] + n[tris[i + 2]];
                if (Vector3.Dot(face, vn) < 0f)
                {
                    int t = tris[i + 1]; tris[i + 1] = tris[i + 2]; tris[i + 2] = t;
                }
            }
        }

        static float Ground(Vector3 a, Vector3 u, float s)
        {
            var p = a + u * s;
            return GameDevTV.RTS.Player.ColonyTileGrid.SampleGroundY(p);
        }

        /// <summary>Short wide ring at <paramref name="at"/>, extending along <paramref name="dirIntoTube"/>; cap faces the building.</summary>
        static void AddCollar(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> tris, Vector3 at, Vector3 dirIntoTube, float r, float len)
        {
            Vector3 f = dirIntoTube; f.y = 0f; f.Normalize();
            Vector3 rt = Vector3.Cross(Vector3.up, f).normalized;
            Vector3 up = Vector3.up;
            Vector3 start = at - f * 0.12f; // tuck slightly toward the building
            int b0 = v.Count;
            for (int ring = 0; ring < 2; ring++)
            {
                Vector3 c = start + f * (ring == 0 ? 0f : len + 0.12f);
                for (int k = 0; k <= Sides; k++)
                {
                    float ang = k / (float)Sides * Mathf.PI * 2f;
                    Vector3 nn = rt * Mathf.Cos(ang) + up * Mathf.Sin(ang);
                    v.Add(c + nn * r); n.Add(nn); uv.Add(new Vector2(k / (float)Sides, ring));
                }
            }
            for (int k = 0; k < Sides; k++)
            {
                int i0 = b0 + k, i1 = i0 + 1, i2 = i0 + Sides + 1, i3 = i2 + 1;
                tris.Add(i0); tris.Add(i2); tris.Add(i1);
                tris.Add(i1); tris.Add(i2); tris.Add(i3);
            }
            // cap toward the building (-f) and shoulder toward the tube (+f)
            AddDisc(v, n, uv, tris, start, -f, rt, up, r, true);
            AddDisc(v, n, uv, tris, start + f * (len + 0.12f), f, rt, up, r, false);
        }

        static void AddDisc(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> tris, Vector3 c, Vector3 normal, Vector3 rt, Vector3 up, float r, bool _)
        {
            int b0 = v.Count;
            v.Add(c); n.Add(normal); uv.Add(Vector2.zero);
            for (int k = 0; k <= Sides; k++)
            {
                float ang = k / (float)Sides * Mathf.PI * 2f;
                v.Add(c + (rt * Mathf.Cos(ang) + up * Mathf.Sin(ang)) * r); n.Add(normal); uv.Add(Vector2.one);
            }
            // winding so the face points along `normal`
            Vector3 e0 = v[b0 + 1] - c, e1 = v[b0 + 2] - c;
            bool flip = Vector3.Dot(Vector3.Cross(e0, e1), normal) < 0f;
            for (int k = 0; k < Sides; k++)
            {
                if (!flip) { tris.Add(b0); tris.Add(b0 + 1 + k); tris.Add(b0 + 2 + k); }
                else { tris.Add(b0); tris.Add(b0 + 2 + k); tris.Add(b0 + 1 + k); }
            }
        }

        /// <summary>Tapered 8-sided footing: wide pad on the ground, narrow post up into the tube.</summary>
        static void AddFooting(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> tris, Vector3 baseP, float topY)
        {
            const int S = 8;
            int b0 = v.Count;
            float h = Mathf.Max(0.05f, topY - baseP.y);
            for (int ring = 0; ring < 2; ring++)
            {
                float rr = ring == 0 ? 0.36f : 0.2f;
                float y = ring == 0 ? baseP.y : baseP.y + h;
                for (int k = 0; k <= S; k++)
                {
                    float ang = k / (float)S * Mathf.PI * 2f;
                    var d = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    v.Add(new Vector3(baseP.x, y, baseP.z) + d * rr);
                    n.Add((d + Vector3.up * 0.4f).normalized); uv.Add(new Vector2(k / (float)S, ring));
                }
            }
            for (int k = 0; k < S; k++)
            {
                int i0 = b0 + k, i1 = i0 + 1, i2 = i0 + S + 1, i3 = i2 + 1;
                tris.Add(i0); tris.Add(i1); tris.Add(i2);
                tris.Add(i1); tris.Add(i3); tris.Add(i2);
            }
        }
    }
}
