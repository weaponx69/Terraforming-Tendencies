using System.Collections.Generic;
using GameDevTV.RTS.Utilities;
using UnityEngine;

namespace GameDevTV.RTS.Units
{
    /// <summary>
    /// Procedural Mars Sub-Orbital Hopper (cosmetic). Compact VTOL lander scale: squat propellant hull, tapered nose with
    /// viewport, four splayed landing legs, single Raptor-style bell, side propellant lines and RCS pods, and HG Workshop /
    /// expedition stripes (#E86A2C / #132347). 1 world metre = 1 mesh unit; pivot at foot-pad contact, nose toward +Z.
    /// </summary>
    public static class HopperVehicleMesh
    {
        public const string RootName = "MarsSuborbitalHopper";

        static readonly Color Orange = new Color(0.9098f, 0.4157f, 0.1725f); // #E86A2C
        static readonly Color Navy = new Color(0.0745f, 0.1373f, 0.2784f);   // #132347

        const int Hull = 0, NavyBand = 1, OrangeBand = 2, Engine = 3, Glass = 4, Dark = 5;
        const int SubCount = 6;

        static Mesh mesh;
        static Material[] mats;

        public static Mesh Mesh
        {
            get
            {
                if (mesh == null) mesh = Build();
                return mesh;
            }
        }

        public static Material[] Materials
        {
            get
            {
                if (mats != null && mats[0] != null) return mats;
                mats = new[]
                {
                    Lit("HopperHull", new Color(0.76f, 0.78f, 0.81f), 0.55f, 0.58f),
                    Lit("HopperNavy", Navy, 0.35f, 0.48f),
                    Lit("HopperOrange", Orange, 0.28f, 0.42f),
                    Lit("HopperEngine", new Color(0.20f, 0.19f, 0.21f), 0.72f, 0.38f),
                    Lit("HopperGlass", new Color(0.10f, 0.14f, 0.20f), 0.12f, 0.88f),
                    Lit("HopperDark", new Color(0.11f, 0.11f, 0.12f), 0.45f, 0.32f),
                };
                return mats;
            }
        }

        /// <summary>Approximate horizontal radius in metres for placement clearance.</summary>
        public const float FootprintRadiusM = 2.35f;

        public static GameObject CreateInstance(Transform parent, Vector3 localPos, float yawDegrees, bool underRepair)
        {
            var go = new GameObject(RootName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);
            go.transform.localScale = Vector3.one;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = Mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = Materials;
            if (underRepair) AttachRepairCue(go.transform);
            return go;
        }

        static void AttachRepairCue(Transform hopper)
        {
            var cue = new GameObject("HopperRepairCue");
            cue.transform.SetParent(hopper, false);
            cue.transform.localPosition = new Vector3(0f, 3.6f, 0.2f);
            var mat = Lit("HopperRepairLamp", Orange, 0.1f, 0.55f, Orange * 0.65f);
            var lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            lamp.name = "RepairBeacon";
            Object.Destroy(lamp.GetComponent<Collider>());
            lamp.transform.SetParent(cue.transform, false);
            lamp.transform.localScale = Vector3.one * 0.22f;
            var r = lamp.GetComponent<MeshRenderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            var stand = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stand.name = "RepairStand";
            Object.Destroy(stand.GetComponent<Collider>());
            stand.transform.SetParent(cue.transform, false);
            stand.transform.localPosition = new Vector3(0f, -0.35f, 0f);
            stand.transform.localScale = new Vector3(0.06f, 0.35f, 0.06f);
            var sr = stand.GetComponent<MeshRenderer>();
            if (sr != null && mat != null) sr.sharedMaterial = Materials[Dark];
        }

        static Material Lit(string name, Color c, float metallic, float smooth, Color? emission = null)
        {
            var m = TTShader.CreateLit(name);
            if (m == null) return null;
            m.enableInstancing = false;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (emission.HasValue && emission.Value.maxColorComponent > 0.001f && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
            }
            return m;
        }

        static Mesh Build()
        {
            var d = new Draft(SubCount);
            // Propellant tank (squat cylinder)
            d.Cylinder(new Vector3(0f, 1.55f, 0f), 1.05f, 3.0f, 20, Hull);
            d.Cylinder(new Vector3(0f, 3.05f, 0f), 0.72f, 1.45f, 16, Hull);
            // Intertank band + expedition markings
            d.Cylinder(new Vector3(0f, 2.05f, 0f), 1.08f, 0.22f, 20, NavyBand);
            d.Cylinder(new Vector3(0f, 2.62f, 0f), 1.02f, 0.14f, 20, OrangeBand);
            // Nose crew/cargo pod
            d.Cone(new Vector3(0f, 4.35f, 0f), 0.62f, 1.55f, 14, Hull);
            d.Box(new Vector3(0f, 4.15f, 0.48f), new Vector3(0.38f, 0.32f, 0.08f), Glass);
            d.Box(new Vector3(0f, 4.0f, 0.52f), new Vector3(0.44f, 0.38f, 0.04f), Dark);
            // Side LOX/LCH4 lines
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 1.12f;
                d.Cylinder(new Vector3(x, 1.85f, 0.15f), 0.07f, 2.5f, 8, Dark);
                d.Box(new Vector3(x * 0.92f, 2.95f, 0.35f), new Vector3(0.22f, 0.16f, 0.28f), Engine);
            }
            // RCS thruster pods (four around intertank)
            for (int i = 0; i < 4; i++)
            {
                float a = (45f + i * 90f) * Mathf.Deg2Rad;
                float cx = Mathf.Cos(a) * 1.18f, cz = Mathf.Sin(a) * 1.18f;
                d.Box(new Vector3(cx, 2.75f, cz), new Vector3(0.18f, 0.14f, 0.22f), Dark);
                d.Cylinder(new Vector3(cx, 2.62f, cz + 0.12f), 0.04f, 0.12f, 6, Engine);
            }
            // Landing legs (four splayed)
            for (int i = 0; i < 4; i++)
            {
                float a = (35f + i * 90f) * Mathf.Deg2Rad;
                float ex = Mathf.Cos(a) * 1.55f, ez = Mathf.Sin(a) * 1.55f;
                Vector3 foot = new Vector3(ex, 0.08f, ez);
                Vector3 knee = new Vector3(ex * 0.55f, 1.35f, ez * 0.55f);
                Vector3 hip = new Vector3(ex * 0.32f, 2.25f, ez * 0.32f);
                d.Strut(hip, knee, 0.11f, Hull);
                d.Strut(knee, foot, 0.10f, Hull);
                d.Box(foot + Vector3.up * 0.04f, new Vector3(0.34f, 0.06f, 0.34f), Dark);
            }
            // Main engine bell
            d.Cone(new Vector3(0f, 0.55f, 0f), 0.55f, 0.95f, 18, Engine, flip: true);
            d.Cylinder(new Vector3(0f, 0.18f, 0f), 0.38f, 0.22f, 14, Engine);
            d.Cylinder(new Vector3(0f, 0.05f, 0f), 0.42f, 0.08f, 12, Dark);
            // Subtle HG stripe on nose
            d.Cylinder(new Vector3(0f, 3.55f, 0f), 0.74f, 0.10f, 16, OrangeBand);

            return d.ToMesh("MarsSuborbitalHopper");
        }

        sealed class Draft
        {
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Vector3> norms = new List<Vector3>();
            readonly List<int>[] tris;

            public Draft(int subs)
            {
                tris = new List<int>[subs];
                for (int i = 0; i < subs; i++) tris[i] = new List<int>();
            }

            public void Box(Vector3 center, Vector3 half, int sub)
            {
                Vector3 hx = new Vector3(half.x, 0f, 0f), hy = new Vector3(0f, half.y, 0f), hz = new Vector3(0f, 0f, half.z);
                Vector3 a = center - hx - hy - hz, b = center + hx - hy - hz, c = center + hx + hy - hz, d0 = center - hx + hy - hz;
                Vector3 e = center - hx - hy + hz, f = center + hx - hy + hz, g = center + hx + hy + hz, h = center - hx + hy + hz;
                Quad(a, b, c, d0, -Vector3.forward, sub);
                Quad(f, e, h, g, Vector3.forward, sub);
                Quad(e, a, d0, h, -Vector3.right, sub);
                Quad(b, f, g, c, Vector3.right, sub);
                Quad(d0, c, g, h, Vector3.up, sub);
                Quad(e, f, b, a, Vector3.down, sub);
            }

            public void Cylinder(Vector3 center, float radius, float height, int segments, int sub)
            {
                int baseRing = verts.Count;
                float half = height * 0.5f;
                for (int i = 0; i < segments; i++)
                {
                    float a = (Mathf.PI * 2f * i) / segments;
                    float c = Mathf.Cos(a), s = Mathf.Sin(a);
                    Vector3 n = new Vector3(c, 0f, s);
                    verts.Add(center + n * radius + Vector3.up * half);
                    norms.Add(n);
                    verts.Add(center + n * radius - Vector3.up * half);
                    norms.Add(n);
                }
                for (int i = 0; i < segments; i++)
                {
                    int i0 = baseRing + i * 2, i1 = baseRing + ((i + 1) % segments) * 2;
                    tris[sub].Add(i0); tris[sub].Add(i1); tris[sub].Add(i0 + 1);
                    tris[sub].Add(i1); tris[sub].Add(i1 + 1); tris[sub].Add(i0 + 1);
                }
                Cap(center + Vector3.up * half, Vector3.up, radius, segments, sub);
                Cap(center - Vector3.up * half, Vector3.down, radius, segments, sub);
            }

            public void Cone(Vector3 tip, float radius, float height, int segments, int sub, bool flip = false)
            {
                Vector3 baseCenter = tip + (flip ? Vector3.up : Vector3.down) * height;
                Vector3 axis = flip ? Vector3.down : Vector3.up;
                int hub = verts.Count;
                verts.Add(flip ? baseCenter : tip);
                norms.Add(axis);
                int rim = verts.Count;
                for (int i = 0; i < segments; i++)
                {
                    float a = (Mathf.PI * 2f * i) / segments;
                    Vector3 n = new Vector3(Mathf.Cos(a), 0.35f * (flip ? -1f : 1f), Mathf.Sin(a)).normalized;
                    verts.Add(baseCenter + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
                    norms.Add(n);
                }
                for (int i = 0; i < segments; i++)
                {
                    int a = rim + i, b = rim + (i + 1) % segments;
                    if (flip) { tris[sub].Add(hub); tris[sub].Add(b); tris[sub].Add(a); }
                    else { tris[sub].Add(hub); tris[sub].Add(a); tris[sub].Add(b); }
                }
            }

            public void Strut(Vector3 a, Vector3 b, float radius, int sub)
            {
                Vector3 d = b - a;
                float len = d.magnitude;
                if (len < 0.001f) return;
                Quaternion rot = Quaternion.FromToRotation(Vector3.up, d / len);
                int ring = verts.Count;
                const int seg = 6;
                for (int i = 0; i < seg; i++)
                {
                    float ang = (Mathf.PI * 2f * i) / seg;
                    Vector3 off = rot * new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
                    verts.Add(a + off);
                    norms.Add(off.normalized);
                    verts.Add(b + off);
                    norms.Add(off.normalized);
                }
                for (int i = 0; i < seg; i++)
                {
                    int i0 = ring + i * 2, i1 = ring + ((i + 1) % seg) * 2;
                    tris[sub].Add(i0); tris[sub].Add(i1); tris[sub].Add(i0 + 1);
                    tris[sub].Add(i1); tris[sub].Add(i1 + 1); tris[sub].Add(i0 + 1);
                }
            }

            void Cap(Vector3 center, Vector3 normal, float radius, int segments, int sub)
            {
                int hub = verts.Count;
                verts.Add(center);
                norms.Add(normal);
                int rim = verts.Count;
                for (int i = 0; i < segments; i++)
                {
                    float a = (Mathf.PI * 2f * i) / segments;
                    verts.Add(center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
                    norms.Add(normal);
                }
                bool flip = normal.y < 0f;
                for (int i = 0; i < segments; i++)
                {
                    int a = rim + i, b = rim + (i + 1) % segments;
                    if (flip) { tris[sub].Add(hub); tris[sub].Add(a); tris[sub].Add(b); }
                    else { tris[sub].Add(hub); tris[sub].Add(b); tris[sub].Add(a); }
                }
            }

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d0, Vector3 n, int sub)
            {
                int i0 = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d0);
                norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
                tris[sub].Add(i0); tris[sub].Add(i0 + 1); tris[sub].Add(i0 + 2);
                tris[sub].Add(i0); tris[sub].Add(i0 + 2); tris[sub].Add(i0 + 3);
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(verts);
                m.SetNormals(norms);
                m.subMeshCount = tris.Length;
                for (int i = 0; i < tris.Length; i++) m.SetTriangles(tris[i], i);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}