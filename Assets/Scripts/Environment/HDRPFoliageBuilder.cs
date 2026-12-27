using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace GameDevTV.RTS.Environment
{
    /// <summary>
    /// Procedural HDRP botanical foliage builder for terraformed Mars:
    /// replaces simplistic primitive spheres/cylinders with multi-tiered branching conifer pines,
    /// bifurcating broadleaf grove trees, woody Martian shrubs, and arched sedge/meadow grass tufts,
    /// textured with real PBR bark + alpha-clipped double-sided botanical leaf/needle cards and subtle wind sway.
    /// </summary>
    public static class HDRPFoliageBuilder
    {
        const string ResRoot = "TT/HDRP_Terrain/";

        public struct FoliageAssetPack
        {
            public Mesh SedgeTuftMesh;
            public Mesh WoodyShrubMesh;
            public Mesh PineTreeMesh;
            public Mesh BroadleafTreeMesh;

            public Material BarkMat;
            public Material[] PineMats;
            public Material[] BroadleafMats;
            public Material[] SedgeMats;

            public bool Valid =>
                BarkMat != null && PineTreeMesh != null && BroadleafTreeMesh != null
                && WoodyShrubMesh != null && SedgeTuftMesh != null;
        }

        static FoliageAssetPack cached;
        static bool built;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            built = false;
            cached = default;
        }

        public static FoliageAssetPack GetOrBuildPack()
        {
            if (built && cached.Valid) return cached;
            built = true;

            Shader litShader = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            if (litShader == null) return cached;

            var barkAlb = Resources.Load<Texture2D>(ResRoot + "TreeBark_Albedo");
            var barkNor = Resources.Load<Texture2D>(ResRoot + "TreeBark_Normal");
            var barkMask = Resources.Load<Texture2D>(ResRoot + "TreeBark_MaskMap");

            var pineAlb = Resources.Load<Texture2D>(ResRoot + "FoliagePine_Albedo");
            var pineNor = Resources.Load<Texture2D>(ResRoot + "FoliagePine_Normal");
            var leafAlb = Resources.Load<Texture2D>(ResRoot + "FoliageBroadleaf_Albedo");
            var leafNor = Resources.Load<Texture2D>(ResRoot + "FoliageBroadleaf_Normal");
            var sedgeAlb = Resources.Load<Texture2D>(ResRoot + "FoliageSedge_Albedo");
            var sedgeNor = Resources.Load<Texture2D>(ResRoot + "FoliageSedge_Normal");

            cached.BarkMat = MakeBarkMaterial(litShader, barkAlb, barkNor, barkMask);
            cached.PineMats = new[]
            {
                MakeFoliageCardMaterial(litShader, "HDRP_FloraPineDeep", pineAlb, pineNor, new Color(0.84f, 0.94f, 0.84f, 1f), 0.36f),
                MakeFoliageCardMaterial(litShader, "HDRP_FloraPineSpruce", pineAlb, pineNor, new Color(0.76f, 0.90f, 0.86f, 1f), 0.36f),
                MakeFoliageCardMaterial(litShader, "HDRP_FloraPineHighland", pineAlb, pineNor, new Color(0.92f, 0.96f, 0.80f, 1f), 0.36f),
            };
            cached.BroadleafMats = new[]
            {
                MakeFoliageCardMaterial(litShader, "HDRP_FloraBroadleafForest", leafAlb, leafNor, new Color(0.88f, 0.96f, 0.82f, 1f), 0.40f),
                MakeFoliageCardMaterial(litShader, "HDRP_FloraBroadleafMeadow", leafAlb, leafNor, new Color(0.96f, 1.00f, 0.80f, 1f), 0.40f),
                MakeFoliageCardMaterial(litShader, "HDRP_FloraBroadleafSage", leafAlb, leafNor, new Color(0.80f, 0.90f, 0.78f, 1f), 0.40f),
            };
            cached.SedgeMats = new[]
            {
                MakeFoliageCardMaterial(litShader, "HDRP_FloraSedgeLush", sedgeAlb, sedgeNor, new Color(0.88f, 0.96f, 0.78f, 1f), 0.32f),
                MakeFoliageCardMaterial(litShader, "HDRP_FloraSedgeOlive", sedgeAlb, sedgeNor, new Color(0.94f, 0.92f, 0.72f, 1f), 0.32f),
                MakeFoliageCardMaterial(litShader, "HDRP_FloraSedgeMoss", sedgeAlb, sedgeNor, new Color(0.78f, 0.92f, 0.76f, 1f), 0.32f),
            };

            cached.PineTreeMesh = BuildPineTreeMesh();
            cached.BroadleafTreeMesh = BuildBroadleafTreeMesh();
            cached.WoodyShrubMesh = BuildShrubMesh();
            cached.SedgeTuftMesh = BuildSedgeTuftMesh();

            return cached;
        }

        static Material MakeBarkMaterial(Shader shader, Texture2D albedo, Texture2D normal, Texture2D mask)
        {
            var m = new Material(shader)
            {
                name = "HDRP_FloraBark",
                enableInstancing = true,
                hideFlags = HideFlags.HideAndDontSave
            };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(0.78f, 0.70f, 0.64f, 1f));
            if (albedo != null && m.HasProperty("_BaseColorMap"))
            {
                m.SetTexture("_BaseColorMap", albedo);
                m.SetTextureScale("_BaseColorMap", new Vector2(1.5f, 3.0f));
            }
            if (normal != null && m.HasProperty("_NormalMap"))
            {
                m.SetTexture("_NormalMap", normal);
                m.SetTextureScale("_NormalMap", new Vector2(1.5f, 3.0f));
                if (m.HasProperty("_NormalScale")) m.SetFloat("_NormalScale", 1.35f);
                m.EnableKeyword("_NORMALMAP");
                m.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
            }
            if (mask != null && m.HasProperty("_MaskMap"))
            {
                m.SetTexture("_MaskMap", mask);
                m.SetTextureScale("_MaskMap", new Vector2(1.5f, 3.0f));
                if (m.HasProperty("_SmoothnessRemapMin")) m.SetFloat("_SmoothnessRemapMin", 0.02f);
                if (m.HasProperty("_SmoothnessRemapMax")) m.SetFloat("_SmoothnessRemapMax", 0.12f);
                m.EnableKeyword("_MASKMAP");
            }
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.08f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        static Material MakeFoliageCardMaterial(Shader shader, string name, Texture2D albedo, Texture2D normal, Color tint, float cutoff)
        {
            var m = new Material(shader)
            {
                name = name,
                enableInstancing = true,
                hideFlags = HideFlags.HideAndDontSave
            };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            if (albedo != null && m.HasProperty("_BaseColorMap"))
                m.SetTexture("_BaseColorMap", albedo);
            if (normal != null && m.HasProperty("_NormalMap"))
            {
                m.SetTexture("_NormalMap", normal);
                if (m.HasProperty("_NormalScale")) m.SetFloat("_NormalScale", 1.15f);
                m.EnableKeyword("_NORMALMAP");
                m.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
            }
            if (m.HasProperty("_AlphaCutoffEnable")) m.SetFloat("_AlphaCutoffEnable", 1f);
            if (m.HasProperty("_AlphaCutoff")) m.SetFloat("_AlphaCutoff", cutoff);
            if (m.HasProperty("_AlphaCutoffShadow")) m.SetFloat("_AlphaCutoffShadow", cutoff);
            if (m.HasProperty("_DoubleSidedEnable")) m.SetFloat("_DoubleSidedEnable", 1f);
            if (m.HasProperty("_DoubleSidedNormalMode")) m.SetFloat("_DoubleSidedNormalMode", 0f); // Flip
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.16f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        // ---------------- Procedural Botanical Meshes ----------------

        class MeshBuilder
        {
            public readonly List<Vector3> Verts = new();
            public readonly List<Vector2> Uvs = new();
            public readonly List<int> Tris = new();

            public void AddTaperedBranch(Vector3 start, Vector3 end, float r0, float r1, int sides, float bend = 0f, Vector3 bendDir = default)
            {
                const int rings = 3;
                Vector3 dir = end - start;
                float len = dir.magnitude;
                if (len < 0.001f) return;
                Vector3 up = dir / len;
                Vector3 right = Vector3.Cross(up, Mathf.Abs(up.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                Vector3 fwd = Vector3.Cross(right, up).normalized;
                if (bendDir.sqrMagnitude < 0.001f) bendDir = right;

                int baseIdx = Verts.Count;
                for (int r = 0; r <= rings; r++)
                {
                    float t = r / (float)rings;
                    float rad = Mathf.Lerp(r0, r1, t);
                    // Root flare near bottom of main trunks
                    if (r == 0 && r0 > 0.09f) rad *= 1.32f;
                    Vector3 center = Vector3.Lerp(start, end, t) + bendDir * (Mathf.Sin(t * Mathf.PI) * bend);
                    for (int s = 0; s <= sides; s++)
                    {
                        float a = (s / (float)sides) * Mathf.PI * 2f;
                        Vector3 offset = (right * Mathf.Cos(a) + fwd * Mathf.Sin(a)) * rad;
                        Verts.Add(center + offset);
                        Uvs.Add(new Vector2(s / (float)sides, t * len));
                    }
                }
                int stride = sides + 1;
                for (int r = 0; r < rings; r++)
                {
                    for (int s = 0; s < sides; s++)
                    {
                        int a = baseIdx + r * stride + s;
                        int b = a + 1;
                        int c = a + stride;
                        int d = c + 1;
                        Tris.Add(a); Tris.Add(c); Tris.Add(b);
                        Tris.Add(b); Tris.Add(c); Tris.Add(d);
                    }
                }
            }

            /// <summary>
            /// Adds an arched 2x2 botanical frond card anchored at its stem base (v=0) and extending along +forward (v=1).
            /// </summary>
            public void AddCurvedCard(Vector3 anchor, Quaternion rot, float width, float length, float archDroop, float cupLift)
            {
                int baseIdx = Verts.Count;
                // 3x3 curved grid gives realistic organic droop & cross-cupping instead of rigid flat billboards
                for (int iy = 0; iy <= 2; iy++)
                {
                    float v = iy * 0.5f;
                    float droop = -archDroop * (v * v);
                    float z = v * length;
                    for (int ix = 0; ix <= 2; ix++)
                    {
                        float u = ix * 0.5f;
                        float x = (u - 0.5f) * width;
                        float cup = cupLift * (1f - Mathf.Abs(u - 0.5f) * 2f);
                        Vector3 local = new Vector3(x, droop + cup, z);
                        Verts.Add(anchor + rot * local);
                        Uvs.Add(new Vector2(u, v));
                    }
                }
                for (int iy = 0; iy < 2; iy++)
                {
                    for (int ix = 0; ix < 2; ix++)
                    {
                        int a = baseIdx + iy * 3 + ix;
                        int b = a + 1;
                        int c = a + 3;
                        int d = c + 1;
                        Tris.Add(a); Tris.Add(c); Tris.Add(b);
                        Tris.Add(b); Tris.Add(c); Tris.Add(d);
                    }
                }
            }

            /// <summary>
            /// Adds an upright arched grass/sedge card anchored at ground center (v=0) rising along +Y (v=1).
            /// </summary>
            public void AddUprightTuftCard(Vector3 anchor, float yawDeg, float leanDeg, float width, float height, float arch)
            {
                Quaternion rot = Quaternion.Euler(leanDeg, yawDeg, 0f);
                int baseIdx = Verts.Count;
                for (int iy = 0; iy <= 2; iy++)
                {
                    float v = iy * 0.5f;
                    float y = v * height;
                    float zBend = arch * (v * v);
                    for (int ix = 0; ix <= 1; ix++)
                    {
                        float u = ix;
                        float x = (u - 0.5f) * width;
                        Verts.Add(anchor + rot * new Vector3(x, y, zBend));
                        Uvs.Add(new Vector2(u, v));
                    }
                }
                for (int iy = 0; iy < 2; iy++)
                {
                    int a = baseIdx + iy * 2;
                    int b = a + 1;
                    int c = a + 2;
                    int d = a + 3;
                    Tris.Add(a); Tris.Add(b); Tris.Add(c);
                    Tris.Add(b); Tris.Add(d); Tris.Add(c);
                }
            }
        }

        static Mesh CombineTwoSubmeshes(string name, MeshBuilder wood, MeshBuilder leaf)
        {
            var mesh = new Mesh { name = name };
            int wCount = wood.Verts.Count;
            var verts = new List<Vector3>(wCount + leaf.Verts.Count);
            var uvs = new List<Vector2>(wCount + leaf.Uvs.Count);
            verts.AddRange(wood.Verts);
            verts.AddRange(leaf.Verts);
            uvs.AddRange(wood.Uvs);
            uvs.AddRange(leaf.Uvs);

            var leafTris = new int[leaf.Tris.Count];
            for (int i = 0; i < leaf.Tris.Count; i++) leafTris[i] = leaf.Tris[i] + wCount;

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(wood.Tris, 0);
            mesh.SetTriangles(leafTris, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh BuildPineTreeMesh()
        {
            var wood = new MeshBuilder();
            var leaf = new MeshBuilder();

            // Tapered slightly organic conifer trunk (3.9m tall)
            wood.AddTaperedBranch(new Vector3(0f, 0f, 0f), new Vector3(0.04f, 1.55f, -0.02f), 0.16f, 0.105f, 7, 0.04f, Vector3.right);
            wood.AddTaperedBranch(new Vector3(0.04f, 1.50f, -0.02f), new Vector3(-0.02f, 3.05f, 0.03f), 0.105f, 0.055f, 6, 0.03f, Vector3.forward);
            wood.AddTaperedBranch(new Vector3(-0.02f, 3.00f, 0.03f), new Vector3(0f, 3.90f, 0f), 0.055f, 0.015f, 5);

            // 5 conical tiers of whorled radiating boughs + curved needle fronds
            float[] tierHeights = { 1.05f, 1.62f, 2.18f, 2.74f, 3.26f };
            float[] tierRadii   = { 1.48f, 1.28f, 1.04f, 0.78f, 0.50f };
            int[]   tierCounts  = { 7, 6, 6, 5, 4 };

            for (int t = 0; t < tierHeights.Length; t++)
            {
                float h = tierHeights[t];
                float rad = tierRadii[t];
                int cnt = tierCounts[t];
                float angleOff = t * 31.5f;

                for (int i = 0; i < cnt; i++)
                {
                    float yaw = angleOff + (i / (float)cnt) * 360f + ((i * 19 + t * 7) % 13 - 6);
                    float radYaw = yaw * Mathf.Deg2Rad;
                    Vector3 dir = new Vector3(Mathf.Sin(radYaw), 0f, Mathf.Cos(radYaw));
                    Vector3 root = new Vector3(0f, h, 0f);
                    Vector3 tip = root + dir * (rad * 0.72f) + Vector3.down * (rad * 0.12f);

                    // Woody structural limb for lower 3 tiers
                    if (t < 3)
                        wood.AddTaperedBranch(root, tip, 0.042f - t * 0.008f, 0.014f, 4);

                    // Primary outward drooping needle frond
                    float pitch = 14f - t * 4.5f;
                    Quaternion qMain = Quaternion.Euler(pitch, yaw, ((i % 2 == 0) ? 10f : -10f));
                    leaf.AddCurvedCard(root + dir * 0.06f, qMain, rad * 0.88f, rad * 1.08f, rad * 0.24f, rad * 0.10f);

                    // Crossed vertical/angled needle spray so top-down & low RTS cameras both see rich volume
                    Quaternion qCross = Quaternion.Euler(pitch - 16f, yaw + 14f, 46f);
                    leaf.AddCurvedCard(root + dir * 0.14f, qCross, rad * 0.68f, rad * 0.92f, rad * 0.16f, rad * 0.06f);
                }
            }

            // Crown leader tufts at apex
            for (int i = 0; i < 3; i++)
            {
                float yaw = i * 120f + 15f;
                leaf.AddCurvedCard(new Vector3(0f, 3.38f, 0f), Quaternion.Euler(-58f, yaw, 0f), 0.42f, 0.68f, 0.05f, 0.04f);
            }

            return CombineTwoSubmeshes("HDRP_PineTree", wood, leaf);
        }

        static Mesh BuildBroadleafTreeMesh()
        {
            var wood = new MeshBuilder();
            var leaf = new MeshBuilder();

            // Flared trunk up to main fork
            Vector3 fork = new Vector3(0.03f, 1.45f, -0.02f);
            wood.AddTaperedBranch(Vector3.zero, fork, 0.17f, 0.11f, 7, 0.05f, Vector3.right);

            // 5 primary diverging structural limbs
            Vector3[] limbTips =
            {
                new Vector3( 0.82f, 2.52f,  0.34f),
                new Vector3(-0.76f, 2.46f,  0.42f),
                new Vector3( 0.30f, 2.68f, -0.78f),
                new Vector3(-0.48f, 2.38f, -0.62f),
                new Vector3( 0.06f, 3.12f,  0.08f),
            };

            for (int i = 0; i < limbTips.Length; i++)
            {
                Vector3 tip = limbTips[i];
                wood.AddTaperedBranch(fork, tip, 0.082f, 0.030f, 5, 0.06f, Vector3.up);

                // Secondary sub-twig
                Vector3 mid = Vector3.Lerp(fork, tip, 0.58f);
                Vector3 subTip = mid + new Vector3((i % 2 == 0 ? 0.38f : -0.38f), 0.42f, (i < 2 ? 0.30f : -0.30f));
                wood.AddTaperedBranch(mid, subTip, 0.042f, 0.016f, 4);

                // Dense cluster of multi-angle broadleaf sprays around each limb tip & sub-twig
                AddLeafCluster(leaf, tip, 0.96f, i * 47f);
                AddLeafCluster(leaf, subTip, 0.78f, i * 73f + 22f);
            }

            // Crown canopy fill
            AddLeafCluster(leaf, new Vector3(0.0f, 2.86f, 0.0f), 1.05f, 11f);

            return CombineTwoSubmeshes("HDRP_BroadleafTree", wood, leaf);
        }

        static void AddLeafCluster(MeshBuilder leaf, Vector3 center, float radius, float seedAngle)
        {
            for (int k = 0; k < 5; k++)
            {
                float yaw = seedAngle + k * 72f;
                float pitch = -28f + (k % 3) * 22f;
                float roll = (k % 2 == 0 ? 28f : -28f);
                Quaternion q = Quaternion.Euler(pitch, yaw, roll);
                Vector3 offset = q * new Vector3(0f, -0.05f, -radius * 0.25f);
                leaf.AddCurvedCard(center + offset, q, radius * 0.95f, radius * 1.12f, radius * 0.18f, radius * 0.10f);
            }
        }

        static Mesh BuildShrubMesh()
        {
            var wood = new MeshBuilder();
            var leaf = new MeshBuilder();

            // 4 splayed gnarled woody stems
            Vector3[] tips =
            {
                new Vector3( 0.28f, 0.44f,  0.16f),
                new Vector3(-0.26f, 0.40f,  0.18f),
                new Vector3( 0.14f, 0.46f, -0.26f),
                new Vector3(-0.18f, 0.36f, -0.22f),
            };
            for (int i = 0; i < tips.Length; i++)
            {
                wood.AddTaperedBranch(Vector3.zero, tips[i], 0.042f, 0.015f, 4);
                float yaw = i * 90f + 18f;
                for (int k = 0; k < 3; k++)
                {
                    Quaternion q = Quaternion.Euler(-16f + k * 14f, yaw + k * 42f, (k == 1 ? 26f : -18f));
                    leaf.AddCurvedCard(tips[i] * 0.72f, q, 0.56f, 0.68f, 0.14f, 0.06f);
                }
            }
            // Center upward leaf crown
            leaf.AddCurvedCard(new Vector3(0f, 0.22f, 0f), Quaternion.Euler(-48f, 25f, 12f), 0.58f, 0.64f, 0.10f, 0.06f);
            leaf.AddCurvedCard(new Vector3(0f, 0.22f, 0f), Quaternion.Euler(-45f, 145f, -12f), 0.58f, 0.64f, 0.10f, 0.06f);

            return CombineTwoSubmeshes("HDRP_WoodyShrub", wood, leaf);
        }

        static Mesh BuildSedgeTuftMesh()
        {
            var sedge = new MeshBuilder();
            // 4 intersecting arched grass cards for full 360-degree & top-down meadow read
            sedge.AddUprightTuftCard(new Vector3(0f, 0f, 0f), 12f, 8f, 0.72f, 0.58f, 0.10f);
            sedge.AddUprightTuftCard(new Vector3(0.05f, 0f, -0.04f), 62f, 12f, 0.68f, 0.52f, 0.12f);
            sedge.AddUprightTuftCard(new Vector3(-0.04f, 0f, 0.05f), 118f, 10f, 0.70f, 0.56f, 0.11f);
            sedge.AddUprightTuftCard(new Vector3(0.02f, 0f, 0.03f), 165f, 14f, 0.64f, 0.48f, 0.14f);

            var mesh = new Mesh { name = "HDRP_SedgeTuft" };
            mesh.SetVertices(sedge.Verts);
            mesh.SetUVs(0, sedge.Uvs);
            mesh.SetTriangles(sedge.Tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>
    /// Lightweight continuous real-time breeze sway on outdoor terraformed trees and shrubs (zero GC).
    /// </summary>
    public sealed class HDRPFoliageWindSway : MonoBehaviour
    {
        struct Entry
        {
            public Transform Tr;
            public Quaternion BaseRot;
            public float Phase;
            public float AmpDeg;
        }

        readonly List<Entry> entries = new();

        public void Register(Transform tr, float ampDeg, float phase)
        {
            if (tr == null) return;
            entries.Add(new Entry
            {
                Tr = tr,
                BaseRot = tr.localRotation,
                Phase = phase,
                AmpDeg = ampDeg
            });
        }

        public void ClearEntries() => entries.Clear();

        void Update()
        {
            if (entries.Count == 0) return;
            float t = Time.time * 1.15f;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var e = entries[i];
                if (e.Tr == null)
                {
                    entries.RemoveAt(i);
                    continue;
                }
                if (!e.Tr.gameObject.activeInHierarchy) continue;
                float gust = Mathf.Sin(t + e.Phase) * 0.7f + Mathf.Sin(t * 2.13f + e.Phase * 1.7f) * 0.3f;
                float swayX = gust * e.AmpDeg;
                float swayZ = Mathf.Cos(t * 0.87f + e.Phase * 1.3f) * e.AmpDeg * 0.65f;
                e.Tr.localRotation = e.BaseRot * Quaternion.Euler(swayX, 0f, swayZ);
            }
        }
    }
}
