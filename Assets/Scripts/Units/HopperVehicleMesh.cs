using System.Collections.Generic;
using GameDevTV.RTS.Utilities;
using UnityEngine;

namespace GameDevTV.RTS.Units
{
    /// <summary>
    /// High-detail procedural Mars Sub-Orbital Hopper (cosmetic). Modelled in metres; instanced at
    /// <see cref="WorldPerMeter"/> (0.4) to match colonists, the rover and camp buildings. Nose +Z, feet at y≈0.
    /// </summary>
    public static class HopperVehicleMesh
    {
        public const string RootName = "MarsSuborbitalHopper";
        /// <summary>Camp world units per real metre (same as <see cref="StarshipCommandPostMesh.WorldPerMeter"/>).</summary>
        public const float WorldPerMeter = 0.4f;

        static readonly Color Orange = new Color(0.9098f, 0.4157f, 0.1725f);
        static readonly Color Navy = new Color(0.0745f, 0.1373f, 0.2784f);
        static readonly Color HullSteel = new Color(0.76f, 0.78f, 0.81f);

        const int Seg = 32;
        const int HullSteelMat = 0, NavyPaint = 1, OrangePaint = 2, Gunmetal = 3, Glass = 4, DarkMatte = 5, DustPad = 6, Chrome = 7, Beacon = 8;
        const int SubCount = 9;

        static Mesh mesh;
        static Material[] mats;
        static Texture2D panelTex;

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
                var hull = Lit("HopperHullSteel", HullSteel, 0.82f, 0.58f);
                if (hull != null && PanelTexture() != null
                    && (hull.HasProperty("_BaseColorMap") || hull.HasProperty("_MainTex")))
                {
                    if (hull.HasProperty("_UnlitColorMap")) hull.SetTexture("_UnlitColorMap", panelTex);
                    else if (hull.HasProperty("_BaseColorMap")) hull.SetTexture("_BaseColorMap", panelTex);
                    if (hull.HasProperty("_MainTex")) hull.SetTexture("_MainTex", panelTex);
                    if (hull.HasProperty("_UnlitColor")) hull.SetColor("_UnlitColor", Color.white);
                    else if (hull.HasProperty("_BaseColor")) hull.SetColor("_BaseColor", Color.white);
                    if (hull.HasProperty("_Color")) hull.SetColor("_Color", Color.white);
                }
                mats = new[]
                {
                    hull,
                    Lit("HopperNavy", Navy, 0.35f, 0.48f),
                    Lit("HopperOrange", Orange, 0.28f, 0.42f),
                    Lit("HopperGunmetal", new Color(0.18f, 0.17f, 0.19f), 0.88f, 0.45f),
                    Lit("HopperGlass", new Color(0.08f, 0.12f, 0.18f), 0.15f, 0.92f),
                    Lit("HopperDark", new Color(0.10f, 0.10f, 0.11f), 0.42f, 0.28f),
                    Lit("HopperDust", new Color(0.52f, 0.38f, 0.28f), 0.12f, 0.18f),
                    Lit("HopperChrome", new Color(0.82f, 0.84f, 0.86f), 0.90f, 0.72f),
                    Lit("HopperBeacon", Orange, 0.1f, 0.65f, new Color(1f, 0.42f, 0.08f) * 1.4f),
                };
                return mats;
            }
        }

        public const float FootprintRadiusM = 2.35f;
        /// <summary>Lowest landing-foot contact in mesh metres (snap uses this, not the engine bell).</summary>
        public const float FootPadContactY = 0.06f;

        public static GameObject CreateInstance(Transform parent, Vector3 localPos, float yawDegrees, bool underRepair)
        {
            var go = new GameObject(RootName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);
            go.transform.localScale = Vector3.one * WorldPerMeter;
            var custom = MarsCustomVehicleLibrary.SpawnVehicle(go.transform, "veh_crew_shuttle", Vector3.zero, 0f, 2.8f, "ShuttleBody");
            if (custom == null)
            {
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = Mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = Materials;
            }
            if (underRepair) AttachRepairCue(go.transform);
            return go;
        }

        static void AttachRepairCue(Transform hopper)
        {
            float top = Mesh.bounds.max.y + 0.35f;
            var cue = new GameObject("HopperRepairCue");
            cue.transform.SetParent(hopper, false);
            cue.transform.localPosition = new Vector3(0.15f, top, 0.35f);
            var mat = Lit("HopperRepairLamp", Orange, 0.15f, 0.62f, Orange * 0.7f);
            var lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            lamp.name = "RepairBeacon";
            Object.Destroy(lamp.GetComponent<Collider>());
            lamp.transform.SetParent(cue.transform, false);
            lamp.transform.localScale = Vector3.one * 0.18f;
            var r = lamp.GetComponent<MeshRenderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            var stand = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stand.name = "RepairStand";
            Object.Destroy(stand.GetComponent<Collider>());
            stand.transform.SetParent(cue.transform, false);
            stand.transform.localPosition = new Vector3(0f, -0.28f, 0f);
            stand.transform.localScale = new Vector3(0.05f, 0.28f, 0.05f);
            var sr = stand.GetComponent<MeshRenderer>();
            if (sr != null) sr.sharedMaterial = Materials[DarkMatte];
        }

        static Texture2D PanelTexture()
        {
            if (panelTex != null) return panelTex;
            const int w = 128, h = 128;
            panelTex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                name = "HopperPanelLines"
            };
            var px = new Color[w * h];
            var baseC = new Color(0.76f, 0.78f, 0.81f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w, v = y / (float)h;
                float seamH = Mathf.PerlinNoise(u * 18f, v * 2f) * 0.04f;
                float seamV = Mathf.PerlinNoise(u * 2f, v * 24f) * 0.04f;
                float ring = (Mathf.Abs(Mathf.Repeat(v * 14f, 1f) - 0.5f) < 0.04f) ? -0.06f : 0f;
                float rivet = (Mathf.Repeat(u * 32f, 1f) < 0.06f && Mathf.Repeat(v * 8f, 1f) < 0.06f) ? -0.08f : 0f;
                float g = 1f + ring + rivet + seamH + seamV;
                px[y * w + x] = baseC * Mathf.Clamp(g, 0.82f, 1.08f);
            }
            panelTex.SetPixels(px);
            panelTex.Apply(false, true);
            return panelTex;
        }

        static Material Lit(string name, Color c, float metallic, float smooth, Color? emission = null)
        {
            var m = TTShader.CreateLit(name);
            if (m == null) return null;
            m.enableInstancing = false;
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (emission.HasValue && emission.Value.maxColorComponent > 0.001f && m.HasProperty("_EmissiveColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissiveColor", emission.Value);
            }
            return m;
        }

        static Mesh Build()
        {
            var d = new Draft(SubCount);
            BuildFuselage(d);
            BuildExpeditionBands(d);
            BuildCockpitAndGreebles(d);
            BuildLandingGear(d);
            BuildEngineBay(d);
            BuildPlumbingAndRcs(d);
            return d.ToMesh("MarsSuborbitalHopper");
        }

        static void BuildFuselage(Draft d)
        {
            d.Cylinder(new Vector3(0f, 1.45f, 0f), 1.06f, 2.75f, Seg, HullSteelMat);
            d.Cylinder(new Vector3(0f, 2.95f, 0f), 1.08f, 0.12f, Seg, HullSteelMat);
            d.Ring(new Vector3(0f, 2.35f, 0f), 1.09f, 1.12f, 0.05f, Seg, HullSteelMat);
            d.Ring(new Vector3(0f, 2.55f, 0f), 1.07f, 1.10f, 0.04f, Seg, HullSteelMat);
            // Taper narrows toward the nose; dome base meets the frustum top (rTop = rBot of dome).
            d.TaperFrustum(new Vector3(0f, 3.82f, 0f), 0.56f, 0.74f, 1.08f, Seg, HullSteelMat);
            d.HemisphereCap(new Vector3(0f, 4.36f, 0f), 0.56f, Seg, HullSteelMat);
            d.Cylinder(new Vector3(0f, 4.94f, 0f), 0.30f, 0.10f, Seg, HullSteelMat);
            d.Cylinder(new Vector3(0f, 5.04f, 0f), 0.38f, 0.12f, Seg, DarkMatte);
            d.Cylinder(new Vector3(0f, 5.12f, 0f), 0.44f, 0.06f, Seg, Gunmetal);
        }

        static void BuildExpeditionBands(Draft d)
        {
            d.Cylinder(new Vector3(0f, 3.15f, 0f), 0.80f, 0.18f, Seg, NavyPaint);
            d.Cylinder(new Vector3(0f, 3.38f, 0f), 0.78f, 0.10f, Seg, OrangePaint);
        }

        static void BuildCockpitAndGreebles(Draft d)
        {
            const float viewZ = 0.66f;
            d.Box(new Vector3(0f, 3.72f, viewZ), new Vector3(0.38f, 0.26f, 0.045f), DarkMatte);
            d.Box(new Vector3(0f, 3.72f, viewZ + 0.03f), new Vector3(0.30f, 0.18f, 0.03f), Glass);
            d.Box(new Vector3(0.42f, 3.25f, 0.38f), new Vector3(0.06f, 0.55f, 0.42f), HullSteelMat);
            d.Box(new Vector3(0.45f, 3.05f, 0.38f), new Vector3(0.04f, 0.38f, 0.32f), DarkMatte);
            d.Cylinder(new Vector3(0.48f, 3.55f, 0.38f), 0.025f, 0.55f, 8, Gunmetal);
            for (int i = 0; i < 3; i++)
                d.Cylinder(new Vector3(0.49f, 3.15f + i * 0.14f, 0.48f), 0.018f, 0.10f, 6, Chrome);
            d.Cylinder(new Vector3(-0.55f, 4.35f, 0f), 0.035f, 0.95f, 8, Gunmetal);
            d.Box(new Vector3(-0.62f, 4.82f, 0f), new Vector3(0.08f, 0.12f, 0.18f), DarkMatte);
            d.Sphere(new Vector3(-0.62f, 4.92f, 0f), 0.06f, 12, 8, Beacon);
            float top = 5.20f;
            d.Cylinder(new Vector3(0.25f, top, -0.35f), 0.02f, 0.42f, 6, Gunmetal);
            d.Sphere(new Vector3(0.25f, top + 0.22f, -0.35f), 0.045f, 10, 6, Beacon);
        }

        static void BuildLandingGear(Draft d)
        {
            for (int i = 0; i < 4; i++)
            {
                float deg = 38f + i * 90f;
                float a = deg * Mathf.Deg2Rad;
                Vector3 outDir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 hip = new Vector3(outDir.x * 0.95f, 2.05f, outDir.z * 0.95f);
                Vector3 foot = new Vector3(outDir.x * 1.62f, 0.06f, outDir.z * 1.62f);
                Vector3 knee = Vector3.Lerp(hip, foot, 0.52f) + Vector3.down * 0.08f;
                d.Box(hip + outDir * 0.08f, new Vector3(0.22f, 0.14f, 0.18f), Gunmetal);
                d.Strut(hip, knee, 0.095f, Gunmetal);
                d.Strut(knee, knee + Vector3.down * 0.35f, 0.11f, HullSteelMat);
                d.Strut(knee + Vector3.down * 0.35f, foot + Vector3.up * 0.12f, 0.07f, Chrome);
                Vector3 skirt = new Vector3(outDir.x * 0.42f, 0.65f, outDir.z * 0.42f);
                d.Strut(skirt, knee, 0.045f, Gunmetal);
                d.Strut(skirt, foot + Vector3.up * 0.18f, 0.04f, Gunmetal);
                d.Cylinder(foot + Vector3.up * 0.05f, 0.20f, 0.06f, Seg, DustPad);
                d.Cylinder(foot + Vector3.up * 0.10f, 0.12f, 0.08f, 16, DustPad);
            }
        }

        static void BuildEngineBay(Draft d)
        {
            d.Cylinder(new Vector3(0f, 0.52f, 0f), 0.62f, 0.28f, Seg, Gunmetal);
            d.Ring(new Vector3(0f, 0.42f, 0f), 0.48f, 0.52f, 0.05f, Seg, Gunmetal);
            d.Ring(new Vector3(0f, 0.22f, 0f), 0.54f, 0.58f, 0.04f, Seg, Gunmetal);
            // Bell stays above foot contact (recessed in the skirt, not the snap point).
            d.Bell(new Vector3(0f, 0.34f, 0f), 0.32f, 0.50f, 0.30f, Seg, Gunmetal);
            d.Cylinder(new Vector3(0f, 0.48f, 0f), 0.38f, 0.18f, Seg, Gunmetal);
            d.Box(new Vector3(0.22f, 0.58f, 0.12f), new Vector3(0.14f, 0.22f, 0.18f), Gunmetal);
            d.Box(new Vector3(-0.18f, 0.55f, -0.15f), new Vector3(0.12f, 0.18f, 0.14f), Gunmetal);
            d.Cylinder(new Vector3(0.22f, 0.62f, 0.12f), 0.04f, 0.16f, 8, Chrome);
            d.Cylinder(new Vector3(-0.18f, 0.58f, -0.15f), 0.035f, 0.14f, 8, Chrome);
        }

        static void BuildPlumbingAndRcs(Draft d)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 1.08f;
                d.Cylinder(new Vector3(x, 1.35f, 0.18f), 0.055f, 2.65f, 12, Gunmetal);
                for (int k = 0; k < 4; k++)
                {
                    float y = 1.1f + k * 0.55f;
                    d.Ring(new Vector3(x, y, 0.18f), 0.07f, 0.09f, 0.03f, 10, Gunmetal);
                }
            }
            for (int i = 0; i < 4; i++)
            {
                float a = (45f + i * 90f) * Mathf.Deg2Rad;
                Vector3 p = new Vector3(Mathf.Cos(a) * 0.98f, 3.05f, Mathf.Sin(a) * 0.98f);
                Vector3 n = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                d.Box(p + n * 0.08f, new Vector3(0.16f, 0.12f, 0.14f), DarkMatte);
                for (int q = 0; q < 4; q++)
                {
                    float qa = q * 90f * Mathf.Deg2Rad;
                    Vector3 off = new Vector3(Mathf.Cos(qa) * 0.05f, 0f, Mathf.Sin(qa) * 0.05f);
                    d.Cylinder(p + n * 0.12f + off, 0.018f, 0.08f, 6, Gunmetal);
                }
            }
        }

        sealed class Draft
        {
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Vector3> norms = new List<Vector3>();
            readonly List<Vector2> uvs = new List<Vector2>();
            readonly List<int>[] tris;
            readonly bool hasUv;

            public Draft(int subs)
            {
                tris = new List<int>[subs];
                for (int i = 0; i < subs; i++) tris[i] = new List<int>();
                hasUv = true;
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
                    Add(center + n * radius + Vector3.up * half, n, new Vector2(i / (float)segments, 1f));
                    Add(center + n * radius - Vector3.up * half, n, new Vector2(i / (float)segments, 0f));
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

            public void Ring(Vector3 center, float rInner, float rOuter, float height, int segments, int sub)
            {
                float half = height * 0.5f;
                int ring = verts.Count;
                for (int i = 0; i < segments; i++)
                {
                    float a = (Mathf.PI * 2f * i) / segments;
                    float c = Mathf.Cos(a), s = Mathf.Sin(a);
                    Vector3 n = new Vector3(c, 0f, s);
                    Add(center + n * rOuter + Vector3.up * half, n, Vector2.zero);
                    Add(center + n * rOuter - Vector3.up * half, n, Vector2.zero);
                    Add(center + n * rInner + Vector3.up * half, n, Vector2.zero);
                    Add(center + n * rInner - Vector3.up * half, n, Vector2.zero);
                }
                for (int i = 0; i < segments; i++)
                {
                    int b = ring + i * 4;
                    int b1 = ring + ((i + 1) % segments) * 4;
                    Quad(b, b1, b1 + 1, b + 1, sub);
                    Quad(b + 2, b + 3, b1 + 3, b1 + 2, sub);
                    Quad(b, b + 2, b1 + 2, b1, sub);
                    Quad(b + 1, b1 + 1, b1 + 3, b + 3, sub);
                }
            }

            public void TaperFrustum(Vector3 center, float rTop, float rBot, float height, int segments, int sub)
            {
                int ring = verts.Count;
                float half = height * 0.5f;
                for (int i = 0; i < segments; i++)
                {
                    float a = (Mathf.PI * 2f * i) / segments;
                    float c = Mathf.Cos(a), s = Mathf.Sin(a);
                    Vector3 n = new Vector3(c, 0.18f, s).normalized;
                    Add(center + new Vector3(c * rTop, half, s * rTop), n, Vector2.zero);
                    Add(center + new Vector3(c * rBot, -half, s * rBot), n, Vector2.zero);
                }
                for (int i = 0; i < segments; i++)
                {
                    int i0 = ring + i * 2, i1 = ring + ((i + 1) % segments) * 2;
                    tris[sub].Add(i0); tris[sub].Add(i1); tris[sub].Add(i0 + 1);
                    tris[sub].Add(i1); tris[sub].Add(i1 + 1); tris[sub].Add(i0 + 1);
                }
                Cap(center + Vector3.up * half, Vector3.up, rTop, segments, sub);
                Cap(center - Vector3.up * half, Vector3.down, rBot, segments, sub);
            }

            public void HemisphereCap(Vector3 center, float radius, int segments, int sub)
            {
                int stacks = segments / 2;
                int start = verts.Count;
                for (int y = 0; y <= stacks; y++)
                {
                    float phi = (y / (float)stacks) * Mathf.PI * 0.5f;
                    float rr = Mathf.Cos(phi) * radius;
                    float yy = Mathf.Sin(phi) * radius;
                    for (int x = 0; x <= segments; x++)
                    {
                        float theta = (x / (float)segments) * Mathf.PI * 2f;
                        Vector3 p = center + new Vector3(Mathf.Cos(theta) * rr, yy, Mathf.Sin(theta) * rr);
                        Add(p, (p - center).normalized, Vector2.zero);
                    }
                }
                int stride = segments + 1;
                for (int y = 0; y < stacks; y++)
                for (int x = 0; x < segments; x++)
                {
                    int i = start + y * stride + x;
                    tris[sub].Add(i); tris[sub].Add(i + stride); tris[sub].Add(i + 1);
                    tris[sub].Add(i + 1); tris[sub].Add(i + stride); tris[sub].Add(i + stride + 1);
                }
            }

            public void Bell(Vector3 throat, float throatR, float lipR, float length, int segments, int sub)
            {
                int hub = verts.Count;
                Add(throat, Vector3.up, Vector2.zero);
                int rim = verts.Count;
                Vector3 lip = throat + Vector3.down * length;
                for (int i = 0; i < segments; i++)
                {
                    float a = (Mathf.PI * 2f * i) / segments;
                    Vector3 p = lip + new Vector3(Mathf.Cos(a) * lipR, 0f, Mathf.Sin(a) * lipR);
                    Vector3 n = (p - throat).normalized;
                    Add(p, n, Vector2.zero);
                }
                for (int i = 0; i < segments; i++)
                {
                    int a = rim + i, b = rim + (i + 1) % segments;
                    tris[sub].Add(hub); tris[sub].Add(b); tris[sub].Add(a);
                }
                Cap(lip, Vector3.down, lipR, segments, sub);
                d_throatRing(throat, throatR, segments, sub);
            }

            void d_throatRing(Vector3 c, float r, int seg, int sub) => Ring(c, r * 0.85f, r, 0.06f, seg, sub);

            public void Box(Vector3 center, Vector3 half, int sub)
            {
                Vector3 hx = new Vector3(half.x, 0f, 0f), hy = new Vector3(0f, half.y, 0f), hz = new Vector3(0f, 0f, half.z);
                Vector3 a = center - hx - hy - hz, b = center + hx - hy - hz, c = center + hx + hy - hz, d0 = center - hx + hy - hz;
                Vector3 e = center - hx - hy + hz, f = center + hx - hy + hz, g = center + hx + hy + hz, h = center - hx + hy + hz;
                QuadTri(a, b, c, d0, -Vector3.forward, sub);
                QuadTri(f, e, h, g, Vector3.forward, sub);
                QuadTri(e, a, d0, h, -Vector3.right, sub);
                QuadTri(b, f, g, c, Vector3.right, sub);
                QuadTri(d0, c, g, h, Vector3.up, sub);
                QuadTri(e, f, b, a, Vector3.down, sub);
            }

            public void Strut(Vector3 a, Vector3 b, float radius, int sub)
            {
                Vector3 d = b - a;
                float len = d.magnitude;
                if (len < 0.001f) return;
                Quaternion rot = Quaternion.FromToRotation(Vector3.up, d / len);
                int ring = verts.Count;
                const int seg = 8;
                for (int i = 0; i < seg; i++)
                {
                    float ang = (Mathf.PI * 2f * i) / seg;
                    Vector3 off = rot * new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
                    Add(a + off, off.normalized, Vector2.zero);
                    Add(b + off, off.normalized, Vector2.zero);
                }
                for (int i = 0; i < seg; i++)
                {
                    int i0 = ring + i * 2, i1 = ring + ((i + 1) % seg) * 2;
                    tris[sub].Add(i0); tris[sub].Add(i1); tris[sub].Add(i0 + 1);
                    tris[sub].Add(i1); tris[sub].Add(i1 + 1); tris[sub].Add(i0 + 1);
                }
            }

            public void Sphere(Vector3 center, float radius, int segU, int segV, int sub)
            {
                int start = verts.Count;
                for (int y = 0; y <= segV; y++)
                {
                    float v = y / (float)segV;
                    float phi = v * Mathf.PI;
                    for (int x = 0; x <= segU; x++)
                    {
                        float u = x / (float)segU;
                        float theta = u * Mathf.PI * 2f;
                        Vector3 n = new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
                        Add(center + n * radius, n, new Vector2(u, v));
                    }
                }
                int stride = segU + 1;
                for (int y = 0; y < segV; y++)
                for (int x = 0; x < segU; x++)
                {
                    int i = start + y * stride + x;
                    tris[sub].Add(i); tris[sub].Add(i + stride); tris[sub].Add(i + 1);
                    tris[sub].Add(i + 1); tris[sub].Add(i + stride); tris[sub].Add(i + stride + 1);
                }
            }

            void Cap(Vector3 center, Vector3 normal, float radius, int segments, int sub)
            {
                int hub = verts.Count;
                Add(center, normal, Vector2.zero);
                int rim = verts.Count;
                for (int i = 0; i < segments; i++)
                {
                    float a = (Mathf.PI * 2f * i) / segments;
                    Add(center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius), normal, Vector2.zero);
                }
                bool flip = normal.y < 0f;
                for (int i = 0; i < segments; i++)
                {
                    int a = rim + i, b = rim + (i + 1) % segments;
                    if (flip) { tris[sub].Add(hub); tris[sub].Add(a); tris[sub].Add(b); }
                    else { tris[sub].Add(hub); tris[sub].Add(b); tris[sub].Add(a); }
                }
            }

            void Quad(int a, int b, int c, int d, int sub)
            {
                tris[sub].Add(a); tris[sub].Add(b); tris[sub].Add(c);
                tris[sub].Add(a); tris[sub].Add(c); tris[sub].Add(d);
            }

            void QuadTri(Vector3 a, Vector3 b, Vector3 c, Vector3 d0, Vector3 n, int sub)
            {
                int i0 = verts.Count;
                Add(a, n, Vector2.zero); Add(b, n, Vector2.zero); Add(c, n, Vector2.zero); Add(d0, n, Vector2.zero);
                tris[sub].Add(i0); tris[sub].Add(i0 + 1); tris[sub].Add(i0 + 2);
                tris[sub].Add(i0); tris[sub].Add(i0 + 2); tris[sub].Add(i0 + 3);
            }

            void Add(Vector3 p, Vector3 n, Vector2 uv)
            {
                verts.Add(p);
                norms.Add(n);
                if (hasUv) uvs.Add(uv);
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                m.indexFormat = verts.Count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                m.SetVertices(verts);
                m.SetNormals(norms);
                if (hasUv && uvs.Count == verts.Count) m.SetUVs(0, uvs);
                m.subMeshCount = tris.Length;
                for (int i = 0; i < tris.Length; i++) m.SetTriangles(tris[i], i);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}