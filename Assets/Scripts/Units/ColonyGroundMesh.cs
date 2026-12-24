using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Utilities;
using UnityEngine;

namespace GameDevTV.RTS.Units
{
    /// <summary>
    /// Deep-core laser, basalt strip mine, and Command Post meshes.
    /// Each one sits on a desert-colored apron so the edge meets the planet ground.
    /// </summary>
    public static class ColonyGroundMesh
    {
        const int Dirt = 0;
        const int Pit = 1;
        const int Metal = 2;
        const int Glow = 3;

        static readonly Color Desert = new(0.74f, 0.40f, 0.16f);
        static readonly Color Soil = new(0.22f, 0.11f, 0.06f);
        static readonly Color Hull = new(0.72f, 0.68f, 0.62f);
        static readonly Color Steel = new(0.28f, 0.30f, 0.32f);
        static readonly Color Accent = new(0.78f, 0.38f, 0.12f);
        static readonly Color Glass = new(0.12f, 0.16f, 0.20f);
        static readonly Color Beam = new(0.55f, 0.92f, 1f);

        const int MeshVersion = 5;
        static int builtVersion;
        static Mesh laserMesh;
        static Mesh stripMesh;
        static Mesh postMesh;
        static Material dirtMat;
        static Material pitMat;
        static Material metalMat;
        static Material hullMat;
        static Material accentMat;
        static Material glassMat;
        static Material beamMat;

        public static void Apply(GameObject root)
        {
            if (root == null) return;
            // Baked prefab meshes stay in Acts / editor. Main Game still swaps Command Post
            // (and friends) to URP Lit vertex meshes — baked FBX materials often read flat/untextured on the slice.
            if (!MainGameController.IsActive)
            {
                foreach (var existing in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (existing != null
                        && existing.gameObject.name.IndexOf("Building Mesh", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        return;
                }
            }
            string name = root.name ?? string.Empty;
            var building = root.GetComponent<BaseBuilding>();
            if (building != null && building.BuildingSO != null)
                name = building.BuildingSO.Name + " " + name;

            if (name.IndexOf("Deep-Core", System.StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Deep Core", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Swap(root, LaserMesh(), DirtMat(), PitMat(), MetalMat(), BeamMat());
            }
            else if (name.IndexOf("Basalt", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Swap(root, StripMesh(), DirtMat(), PitMat(), MetalMat(), AccentMat());
            }
            else if (name.IndexOf("Command Post", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Swap(root, PostMesh(), DirtMat(), HullMat(), AccentMat(), GlassMat());
                ShowCommandPostModel(root);
            }
        }

        /// <summary>Resources path of the Blender Command Post model (Assets/Models/Buildings/CommandPost).</summary>
        public const string CommandPostModelPath = "MainGameModels/CommandPost Model";
        static Mesh commandPostModelMesh;
        static Material commandPostModelMat;
        static bool commandPostModelLooked;

        /// <summary>
        /// Cosmetic only: draw the Blender Command Post model on the same Site Mesh renderer the procedural habitat used.
        /// Same object, pivot, scale and colliders (the model has none), so gameplay is unchanged and the fog/visibility
        /// code that toggles that renderer keeps working. If the model is missing, the procedural mesh stays.
        /// </summary>
        static void ShowCommandPostModel(GameObject root)
        {
            // t70u: the Starship Command Post is the default. StarshipCommandPostMesh.UseStarship = false brings back
            // the lander model below (untouched). Same Site Mesh renderer, pivot, scale and colliders either way.
            if (StarshipCommandPostMesh.UseStarship)
            {
                var ship = FindVisual(root);
                var shipFilter = ship != null ? ship.GetComponent<MeshFilter>() : null;
                if (shipFilter != null)
                {
                    shipFilter.sharedMesh = StarshipCommandPostMesh.Mesh;
                    ship.sharedMaterials = StarshipCommandPostMesh.Materials;
                    StarshipCommandPostMesh.Seat(ship.transform); // t72u: lie along the ground slope (visual only)
                    StarshipCommandPostMesh.EnsureCrewLiftCageOn(ship.transform); // PK 42A: the moving crew lift cage
                    return;
                }
            }
            if (!commandPostModelLooked)
            {
                commandPostModelLooked = true;
                var prefab = Resources.Load<GameObject>(CommandPostModelPath);
                var mf = prefab != null ? prefab.GetComponentInChildren<MeshFilter>(true) : null;
                var mr = prefab != null ? prefab.GetComponentInChildren<MeshRenderer>(true) : null;
                commandPostModelMesh = mf != null ? mf.sharedMesh : null;
                commandPostModelMat = mr != null ? mr.sharedMaterial : null;
            }
            if (commandPostModelMesh == null || commandPostModelMat == null) return;
            var site = FindVisual(root);
            if (site == null) return;
            var filter = site.GetComponent<MeshFilter>();
            if (filter == null) return;
            filter.sharedMesh = commandPostModelMesh;
            site.sharedMaterials = new[] { commandPostModelMat };
        }

        static void EnsureFresh()
        {
            if (builtVersion == MeshVersion) return;
            builtVersion = MeshVersion;
            laserMesh = null;
            stripMesh = null;
            postMesh = null;
        }

        static Mesh LaserMesh()
        {
            EnsureFresh();
            if (laserMesh != null) return laserMesh;
            var d = new Draft();
            d.SquarePad(1.82f, 0.04f, 0.025f, Dirt); // Item 50: square apron (was a round disc)
            d.Slope(0.04f, 1.8f, 0.36f, 1.72f, 24, Dirt);
            d.Ring(0.36f, 1.35f, 1.74f, 24, Dirt);
            d.Slope(0.36f, 1.32f, 0.2f, 0.95f, 22, Pit);
            d.Ring(0.2f, 0.58f, 0.95f, 18, Pit);
            d.Disc(new Vector3(0f, 0.1f, 0f), 0.58f, 0f, 14, Pit);
            Vector3 crown = new Vector3(0f, 1.15f, 0f);
            d.Beam(new Vector3(0.85f, 0.36f, 0.85f), crown, 0.045f, Metal);
            d.Beam(new Vector3(-0.85f, 0.36f, 0.85f), crown, 0.045f, Metal);
            d.Beam(new Vector3(0.85f, 0.36f, -0.85f), crown, 0.045f, Metal);
            d.Beam(new Vector3(-0.85f, 0.36f, -0.85f), crown, 0.045f, Metal);
            d.Box(new Vector3(0f, 1.22f, 0f), new Vector3(0.14f, 0.08f, 0.14f), Glow);
            d.Cylinder(new Vector3(0f, 0.62f, 0f), 0.025f, 0.95f, 6, Vector3.up, Glow);
            laserMesh = d.ToMesh("DeepCoreMiningLaser");
            return laserMesh;
        }

        static Mesh StripMesh()
        {
            EnsureFresh();
            if (stripMesh != null) return stripMesh;
            var d = new Draft();
            d.SquarePad(1.82f, 0.04f, 0.025f, Dirt); // Item 50: square apron (was a round disc)
            d.Slope(0.04f, 1.82f, 0.4f, 1.8f, 24, Dirt);
            d.Ring(0.4f, 1.4f, 1.82f, 24, Dirt);
            d.Slope(0.4f, 1.36f, 0.22f, 0.95f, 22, Pit);
            d.Ring(0.22f, 0.55f, 0.95f, 18, Pit);
            d.Disc(new Vector3(0f, 0.1f, 0f), 0.55f, 0f, 14, Pit);
            d.Box(new Vector3(0f, 0.2f, 0.05f), new Vector3(0.4f, 0.14f, 0.55f), Metal);
            stripMesh = d.ToMesh("BasaltStripMine");
            return stripMesh;
        }

        /// <summary>The low habitat shown on the Command Post. A fresh mesh so it can be saved on the prefab.</summary>
        public static Mesh CreateCommandPostMesh()
        {
            postMesh = null;
            return PostMesh();
        }

        static Mesh PostMesh()
        {
            EnsureFresh();
            if (postMesh != null) return postMesh;
            var d = new Draft();
            d.Disc(Vector3.zero, 2.35f, 0.05f, 22, Dirt);
            d.Slope(0.05f, 2.28f, 0.18f, 1.62f, 18, Dirt);
            d.Disc(Vector3.zero, 1.62f, 0.18f, 18, Dirt);
            d.Box(new Vector3(1.25f, 0.09f, 0.45f), new Vector3(0.78f, 0.09f, 0.5f), Dirt);
            d.Box(new Vector3(-1.0f, 0.08f, -0.78f), new Vector3(0.62f, 0.08f, 0.45f), Dirt);
            d.Cylinder(new Vector3(0f, 0.88f, 0f), 0.95f, 1.32f, 16, Vector3.up, Pit);
            d.Cylinder(new Vector3(0f, 1.72f, 0f), 0.6f, 0.44f, 14, Vector3.up, Pit);
            d.Cylinder(new Vector3(1.05f, 0.58f, 0.18f), 0.36f, 0.62f, 10, Vector3.up, Pit);
            d.Box(new Vector3(0f, 0.58f, 1.05f), new Vector3(0.48f, 0.62f, 0.32f), Pit);
            d.Cylinder(new Vector3(0f, 1.14f, 0f), 0.96f, 0.08f, 16, Vector3.up, Metal);
            d.Cylinder(new Vector3(-0.18f, 2.12f, 0.18f), 0.32f, 0.05f, 10, new Vector3(0.35f, 1f, 0.15f), Pit);
            d.Cylinder(new Vector3(-0.62f, 1.85f, -0.24f), 0.028f, 0.82f, 5, Vector3.up, Pit);
            d.Cylinder(new Vector3(0.18f, 1.92f, -0.4f), 0.022f, 1f, 5, Vector3.up, Pit);
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f + 0.4f;
                d.Box(new Vector3(Mathf.Cos(a) * 0.9f, 0.9f, Mathf.Sin(a) * 0.9f), new Vector3(0.26f, 0.18f, 0.05f), Glow, a);
            }
            postMesh = d.ToMesh("CommandPost");
            return postMesh;
        }

        static void Swap(GameObject root, Mesh mesh, Material a, Material b, Material c, Material d)
        {
            var renderer = FindVisual(root);
            if (renderer == null) return;
            var filter = renderer.GetComponent<MeshFilter>();
            if (filter == null) return;
            filter.sharedMesh = mesh;
            renderer.sharedMaterials = new[] { a, b, c, d };
            renderer.transform.localPosition = Vector3.zero;
            renderer.transform.localRotation = Quaternion.identity;
            renderer.transform.localScale = Vector3.one;
            renderer.gameObject.SetActive(true);
            renderer.gameObject.name = "Site Mesh";
            foreach (var canvas in root.GetComponentsInChildren<Canvas>(true))
            {
                if (canvas.gameObject.name.IndexOf("Label", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    canvas.gameObject.SetActive(false);
            }
            foreach (var other in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (other == null || other == renderer) continue;
                string n = other.gameObject.name.ToLowerInvariant();
                if (n.Contains("label") || n.Contains("canvas") || n.Contains("vision")
                    || n.Contains("selection") || n.Contains("decal") || n.Contains("indicator"))
                    continue;
                if (other.gameObject.name == StarshipCommandPostMesh.CrewLiftCageName) continue; // PK 42A: the moving crew lift cage stays visible
                other.gameObject.SetActive(false);
            }
        }

        static MeshRenderer FindVisual(GameObject root)
        {
            MeshRenderer placeholder = null;
            MeshRenderer building = null;
            MeshRenderer fallback = null;
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer == null) continue;
                string n = renderer.gameObject.name.ToLowerInvariant();
                if (n.Contains("label") || n.Contains("canvas") || n.Contains("vision")
                    || n.Contains("selection") || n.Contains("decal") || n.Contains("indicator"))
                    continue;
                if (n.Contains("site mesh")) return renderer;
                bool shown = renderer.gameObject.activeInHierarchy;
                if (n.Contains("placeholder") && (placeholder == null || shown))
                    placeholder = renderer;
                else if (n.Contains("building_02") && shown)
                    building = renderer;
                else if (fallback == null && shown)
                    fallback = renderer;
            }
            if (placeholder != null) return placeholder;
            if (building != null) return building;
            return fallback;
        }

        static Material DirtMat() => dirtMat ??= Lit("ColonyDirt", Desert, 0.92f, Color.black);
        static Material PitMat() => pitMat ??= Lit("ColonyPit", Soil, 0.94f, Color.black);
        static Material MetalMat() => metalMat ??= Lit("ColonySteel", Steel, 0.48f, Color.black);
        static Material HullMat() => hullMat ??= Lit("ColonyHull", Hull, 0.62f, Color.black);
        static Material AccentMat() => accentMat ??= Lit("ColonyAccent", Accent, 0.55f, Color.black);
        static Material GlassMat() => glassMat ??= Lit("ColonyGlass", Glass, 0.25f, new Color(0.05f, 0.08f, 0.12f));
        static Material BeamMat() => beamMat ??= Lit("ColonyBeam", Beam, 0.2f, Beam * 2.2f);

        static Material Lit(string name, Color color, float roughness, Color emission)
        {
            // WebGL fast boot: never new Material(null) when Lit/Standard are missing from the Boot player.
            var mat = TTShader.CreateLit(name);
            if (mat == null) return null;
            mat.hideFlags = HideFlags.HideAndDontSave;
            if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", color);
            else if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            mat.color = color;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 1f - roughness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", roughness < 0.5f ? 0.35f : 0f);
            if (emission.maxColorComponent > 0.01f && mat.HasProperty("_EmissiveColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissiveColor", emission);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            return mat;
        }

        sealed class Draft
        {
            readonly List<Vector3> verts = new();
            readonly List<Vector3> normals = new();
            readonly List<int>[] tris = { new(), new(), new(), new() };

            public void Box(Vector3 center, Vector3 size, int sub, float yaw = 0f)
            {
                int start = verts.Count;
                Vector3 h = size * 0.5f;
                Vector3[] faces = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
                foreach (var n in faces)
                {
                    Vector3 tangent = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up;
                    Vector3 bitangent = Vector3.Cross(n, tangent).normalized;
                    tangent = Vector3.Cross(bitangent, n).normalized;
                    Vector3 faceCenter = center + Vector3.Scale(n, h);
                    Vector3 tu = Vector3.Scale(tangent, h);
                    Vector3 tv = Vector3.Scale(bitangent, h);
                    int i = verts.Count;
                    verts.Add(faceCenter - tu - tv);
                    verts.Add(faceCenter + tu - tv);
                    verts.Add(faceCenter + tu + tv);
                    verts.Add(faceCenter - tu + tv);
                    for (int k = 0; k < 4; k++) normals.Add(n);
                    tris[sub].Add(i); tris[sub].Add(i + 2); tris[sub].Add(i + 1);
                    tris[sub].Add(i); tris[sub].Add(i + 3); tris[sub].Add(i + 2);
                }
                if (Mathf.Abs(yaw) < 0.001f) return;
                var rot = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
                for (int i = start; i < verts.Count; i++)
                {
                    verts[i] = center + rot * (verts[i] - center);
                    normals[i] = rot * normals[i];
                }
            }

            public void Cylinder(Vector3 center, float radius, float height, int segments, Vector3 axis, int sub)
            {
                axis.Normalize();
                Quaternion align = Quaternion.FromToRotation(Vector3.up, axis);
                float half = height * 0.5f;
                int ring = verts.Count;
                for (int i = 0; i < segments; i++)
                {
                    float a = (Mathf.PI * 2f * i) / segments;
                    Vector3 radial = align * new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                    Vector3 n = radial.normalized;
                    verts.Add(center + axis * half + radial);
                    verts.Add(center - axis * half + radial);
                    normals.Add(n);
                    normals.Add(n);
                }
                for (int i = 0; i < segments; i++)
                {
                    int i0 = ring + i * 2;
                    int i1 = ring + ((i + 1) % segments) * 2;
                    tris[sub].Add(i0); tris[sub].Add(i1); tris[sub].Add(i0 + 1);
                    tris[sub].Add(i1); tris[sub].Add(i1 + 1); tris[sub].Add(i0 + 1);
                }
                Cap(center + axis * half, axis, radius, segments, align, sub);
                Cap(center - axis * half, -axis, radius, segments, align, sub);
            }

            public void Beam(Vector3 a, Vector3 b, float thickness, int sub)
            {
                Vector3 dir = b - a;
                float len = dir.magnitude;
                if (len < 0.001f) return;
                int start = verts.Count;
                Box((a + b) * 0.5f, new Vector3(thickness, len, thickness), sub);
                Quaternion rot = Quaternion.FromToRotation(Vector3.up, dir / len);
                Vector3 mid = (a + b) * 0.5f;
                for (int i = start; i < verts.Count; i++)
                {
                    verts[i] = mid + rot * (verts[i] - mid);
                    normals[i] = rot * normals[i];
                }
            }

            /// <summary>
            /// Item 50: crisp axis-aligned square foundation slab with a small chamfered (beveled) top edge.
            /// The bottom sits on y = 0, so seating a building by its lowest renderer is unchanged.
            /// </summary>
            public void SquarePad(float half, float top, float bevel, int sub)
            {
                bevel = Mathf.Clamp(bevel, 0.005f, Mathf.Min(half * 0.5f, top * 0.8f));
                float shoulder = top - bevel;
                float inner = half - bevel;
                // Straight sides from the ground up to the bevel shoulder.
                Box(new Vector3(0f, shoulder * 0.5f, 0f), new Vector3(half * 2f, shoulder, half * 2f), sub);
                Vector3[] outer = { new(-half, shoulder, -half), new(half, shoulder, -half), new(half, shoulder, half), new(-half, shoulder, half) };
                Vector3[] edge = { new(-inner, top, -inner), new(inner, top, -inner), new(inner, top, inner), new(-inner, top, inner) };
                // Chamfer: four sloped strips from the outer shoulder up to the inner top edge.
                for (int e = 0; e < 4; e++)
                {
                    int e2 = (e + 1) % 4;
                    Vector3 side = (outer[e] + outer[e2]) * 0.5f;
                    side.y = 0f;
                    Vector3 n = (side.normalized + Vector3.up).normalized;
                    int i = verts.Count;
                    verts.Add(outer[e]); verts.Add(outer[e2]); verts.Add(edge[e2]); verts.Add(edge[e]);
                    for (int k = 0; k < 4; k++) normals.Add(n);
                    tris[sub].Add(i); tris[sub].Add(i + 2); tris[sub].Add(i + 1);
                    tris[sub].Add(i); tris[sub].Add(i + 3); tris[sub].Add(i + 2);
                }
                // Flat top.
                int t0 = verts.Count;
                for (int k = 0; k < 4; k++) { verts.Add(edge[k]); normals.Add(Vector3.up); }
                tris[sub].Add(t0); tris[sub].Add(t0 + 2); tris[sub].Add(t0 + 1);
                tris[sub].Add(t0); tris[sub].Add(t0 + 3); tris[sub].Add(t0 + 2);
            }

            public void Disc(Vector3 center, float radius, float y, int segments, int sub)
            {
                Cap(center + Vector3.up * y, Vector3.up, radius, segments, Quaternion.identity, sub);
            }

            public void Ring(float y, float inner, float outer, int segments, int sub)
            {
                int ring = verts.Count;
                for (int i = 0; i < segments; i++)
                {
                    float a = (Mathf.PI * 2f * i) / segments;
                    float c = Mathf.Cos(a);
                    float s = Mathf.Sin(a);
                    verts.Add(new Vector3(c * outer, y, s * outer));
                    verts.Add(new Vector3(c * inner, y, s * inner));
                    normals.Add(Vector3.up);
                    normals.Add(Vector3.up);
                }
                for (int i = 0; i < segments; i++)
                {
                    int i0 = ring + i * 2;
                    int i1 = ring + ((i + 1) % segments) * 2;
                    tris[sub].Add(i0); tris[sub].Add(i0 + 1); tris[sub].Add(i1);
                    tris[sub].Add(i1); tris[sub].Add(i0 + 1); tris[sub].Add(i1 + 1);
                }
            }

            public void Slope(float yTop, float rTop, float yBottom, float rBottom, int segments, int sub, bool faceUp = false)
            {
                int ring = verts.Count;
                for (int i = 0; i < segments; i++)
                {
                    float a = (Mathf.PI * 2f * i) / segments;
                    float c = Mathf.Cos(a);
                    float s = Mathf.Sin(a);
                    Vector3 top = new Vector3(c * rTop, yTop, s * rTop);
                    Vector3 bot = new Vector3(c * rBottom, yBottom, s * rBottom);
                    Vector3 tangent = new Vector3(-s, 0f, c);
                    Vector3 n = Vector3.Cross(tangent, bot - top).normalized;
                    if (faceUp)
                        n = new Vector3(-c, 0.45f, -s).normalized;
                    else if (n.y < 0f)
                        n = -n;
                    if (!faceUp && Mathf.Abs(rTop - rBottom) < 0.001f)
                        n = new Vector3(c, 0.15f, s).normalized;
                    verts.Add(top);
                    verts.Add(bot);
                    normals.Add(n);
                    normals.Add(n);
                }
                for (int i = 0; i < segments; i++)
                {
                    int i0 = ring + i * 2;
                    int i1 = ring + ((i + 1) % segments) * 2;
                    if (faceUp)
                    {
                        tris[sub].Add(i0); tris[sub].Add(i1); tris[sub].Add(i0 + 1);
                        tris[sub].Add(i1); tris[sub].Add(i1 + 1); tris[sub].Add(i0 + 1);
                    }
                    else
                    {
                        tris[sub].Add(i0); tris[sub].Add(i0 + 1); tris[sub].Add(i1);
                        tris[sub].Add(i1); tris[sub].Add(i0 + 1); tris[sub].Add(i1 + 1);
                    }
                }
            }

            void Cap(Vector3 center, Vector3 normal, float radius, int segments, Quaternion align, int sub)
            {
                int hub = verts.Count;
                verts.Add(center);
                normals.Add(normal);
                int rim = verts.Count;
                for (int i = 0; i < segments; i++)
                {
                    float a = (Mathf.PI * 2f * i) / segments;
                    verts.Add(center + align * new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
                    normals.Add(normal);
                }
                bool flip = Vector3.Dot(normal, align * Vector3.up) < 0f;
                for (int i = 0; i < segments; i++)
                {
                    int a = rim + i;
                    int b = rim + (i + 1) % segments;
                    if (flip) { tris[sub].Add(hub); tris[sub].Add(a); tris[sub].Add(b); }
                    else { tris[sub].Add(hub); tris[sub].Add(b); tris[sub].Add(a); }
                }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(verts);
                mesh.SetNormals(normals);
                int count = 0;
                for (int i = 0; i < tris.Length; i++)
                    if (tris[i].Count > 0) count = i + 1;
                mesh.subMeshCount = Mathf.Max(1, count);
                for (int i = 0; i < mesh.subMeshCount; i++)
                    mesh.SetTriangles(tris[i], i);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
