using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Utilities;
using UnityEngine;

namespace GameDevTV.RTS.Units
{
    /// <summary>
    /// Procedural autonomous Mars cargo flatbed rover — six-wheel rocker-bogie hauler with no crew cabin.
    /// Built for URP Lit; front faces +Z; pivot at wheel contact (Y = 0).
    /// </summary>
    public static class CargoRoverVehicleMesh
    {
        public const float WidthMeters = 2.45f;
        public const float LengthMeters = 5.1f;
        public const float WheelRadius = 0.52f;
        /// <summary>Authored mesh is in metres; camp props use game units (1 m = 0.4 units).</summary>
        public const float GameUnitsPerMetre = 0.4f;

        public const string OutpostHubChildName = "OutpostHubVisual";
        public static readonly Vector3 OutpostRoverBesideCommandCenter = new Vector3(4.6f, 0f, 0.4f);
        public static readonly Vector3 OutpostRoverOnLandingPad = new Vector3(0.6f, 0.27f, -1.9f);
        public const float OutpostPadDeckLocalY = 0.27f;

        static readonly Color Navy = new Color(19f / 255f, 35f / 255f, 71f / 255f);
        static readonly Color MarsOrange = new Color(232f / 255f, 106f / 255f, 44f / 255f);
        const int Chassis = 0, Suspension = 1, Wheels = 2, Deck = 3, Cargo = 4, Trim = 5, Glass = 6, Lamp = 7, NavyMark = 8;
        const int SubCount = 9;

        static Mesh cachedMesh;
        static Material[] cachedMats;
        static Texture2D brushedTex;
        static Texture2D treadTex;

        public static Mesh SharedMesh
        {
            get
            {
                if (cachedMesh == null)
                {
                    cachedMesh = BuildMesh();
                    cachedMesh.name = "CargoRoverFlatbed";
                }
                return cachedMesh;
            }
        }

        public static Material[] SharedMaterials
        {
            get
            {
                if (cachedMats == null || cachedMats[0] == null)
                    cachedMats = BuildMaterials();
                return cachedMats;
            }
        }

        /// <summary>World-space logistics apron anchor beside the command post (for convoy / parked visuals).</summary>
        public static bool TryGetParkAnchor(Transform commandPost, bool outpostCamp, out Vector3 worldPosition, out float yawDegrees)
        {
            worldPosition = Vector3.zero;
            yawDegrees = 90f;
            if (commandPost == null) return false;
            if (outpostCamp)
                return TryGetOutpostParkAnchor(commandPost, out worldPosition, out yawDegrees);
            if (StarshipCommandPostMesh.UseStarship)
            {
                Vector3 door = StarshipCommandPostMesh.DoorSpot(commandPost, 2);
                Vector3 lift = StarshipCommandPostMesh.DoorSpot(commandPost, 8);
                Vector3 side = Vector3.Cross(Vector3.up, (lift - door).normalized);
                if (side.sqrMagnitude < 0.01f) side = commandPost.right;
                side.y = 0f;
                side.Normalize();
                worldPosition = door + side * 5.8f;
                worldPosition.y = ColonyTileGrid.SampleGroundY(worldPosition);
                yawDegrees = Mathf.Atan2(side.x, side.z) * Mathf.Rad2Deg + 90f;
                return true;
            }
            worldPosition = commandPost.position + commandPost.right * 5.5f;
            worldPosition.y = ColonyTileGrid.SampleGroundY(worldPosition);
            yawDegrees = commandPost.eulerAngles.y + 90f;
            return true;
        }

        static bool TryGetOutpostParkAnchor(Transform commandPost, out Vector3 worldPosition, out float yawDegrees)
        {
            worldPosition = Vector3.zero;
            yawDegrees = 90f;
            var rover = FindSpawnedRover(commandPost);
            if (rover != null)
            {
                worldPosition = rover.position;
                yawDegrees = rover.eulerAngles.y;
                return true;
            }
            var hub = commandPost.Find(OutpostHubChildName);
            if (hub == null) return false;
            bool cc = MainGameOutpostHub.CommandCenterBuilt;
            Vector3 local = cc ? OutpostRoverBesideCommandCenter : OutpostRoverOnLandingPad;
            yawDegrees = hub.eulerAngles.y + 90f;
            worldPosition = hub.TransformPoint(local);
            if (cc) SnapWorldToGround(ref worldPosition, hub.rotation);
            return true;
        }

        public static Transform FindSpawnedRover(Transform commandPost)
        {
            if (commandPost == null) return null;
            var hub = commandPost.Find(OutpostHubChildName);
            if (hub == null) return null;
            return hub.Find("CargoRover");
        }

        /// <summary>Spawn the full rover hierarchy under <paramref name="parent"/> (world-upright when parent is the hub root).</summary>
        public static GameObject Spawn(Transform parent, Vector3 localPosition, float yawDegrees, bool snapToGround)
        {
            var root = new GameObject("CargoRover");
            if (parent != null)
                root.transform.SetParent(parent, false);
            root.transform.localPosition = localPosition;
            root.transform.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);
            root.transform.localScale = Vector3.one * GameUnitsPerMetre;

            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            var mf = body.AddComponent<MeshFilter>();
            mf.sharedMesh = SharedMesh;
            var mr = body.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.sharedMaterials = SharedMaterials;

            var lidar = new GameObject("LidarPuck");
            lidar.transform.SetParent(root.transform, false);
            lidar.transform.localPosition = new Vector3(0f, 1.42f, 2.05f);
            lidar.AddComponent<CargoRoverLidarSpin>();

            if (snapToGround) SnapToGround(root.transform, SharedMesh);
            return root;
        }

        public static void SnapToGround(Transform root, Mesh mesh)
        {
            if (root == null || mesh == null) return;
            Vector3 worldPos = root.position;
            SnapWorldToGround(ref worldPos, root.rotation, root.lossyScale, mesh.bounds);
            root.position = worldPos;
        }

        static void SnapWorldToGround(ref Vector3 worldPos, Quaternion worldRot)
        {
            SnapWorldToGround(ref worldPos, worldRot, Vector3.one * GameUnitsPerMetre, SharedMesh.bounds);
        }

        static void SnapWorldToGround(ref Vector3 worldPos, Quaternion worldRot, Vector3 lossyScale, Bounds meshBounds)
        {
            float groundY = ColonyTileGrid.SampleGroundY(worldPos);
            float minYWorld = meshBounds.min.y * lossyScale.y;
            float rx = Mathf.Max(0.16f, meshBounds.extents.x * lossyScale.x * 0.75f);
            float rz = Mathf.Max(0.16f, meshBounds.extents.z * lossyScale.z * 0.75f);
            Vector3[] corners =
            {
                worldRot * new Vector3(-rx, 0f, -rz),
                worldRot * new Vector3( rx, 0f, -rz),
                worldRot * new Vector3(-rx, 0f,  rz),
                worldRot * new Vector3( rx, 0f,  rz),
            };
            for (int i = 0; i < corners.Length; i++)
                groundY = Mathf.Max(groundY, ColonyTileGrid.SampleGroundY(worldPos + corners[i]));
            worldPos.y = groundY - minYWorld;
        }

        static Material[] BuildMaterials()
        {
            EnsureTextures();
            return new[]
            {
                TexLit("CargoRoverChassis", new Color(0.70f, 0.72f, 0.76f), brushedTex, 0.55f, 0.48f),
                Lit("CargoRoverSuspension", new Color(0.14f, 0.15f, 0.17f), 0.62f, 0.35f),
                TexLit("CargoRoverWheel", new Color(0.10f, 0.10f, 0.11f), treadTex, 0.05f, 0.22f),
                TexLit("CargoRoverDeck", new Color(0.58f, 0.60f, 0.64f), brushedTex, 0.42f, 0.38f),
                Lit("CargoRoverCargo", new Color(0.32f, 0.34f, 0.38f), 0.72f, 0.40f),
                Lit("CargoRoverTrim", MarsOrange, 0.28f, 0.45f),
                Lit("CargoRoverGlass", new Color(0.20f, 0.24f, 0.30f), 0.88f, 0.12f),
                Lit("CargoRoverLamp", new Color(1f, 0.95f, 0.85f), 0f, 0.85f, new Color(1.1f, 0.85f, 0.45f)),
                Lit("CargoRoverNavy", Navy, 0.35f, 0.50f),
            };
        }

        static void EnsureTextures()
        {
            if (brushedTex == null)
            {
                brushedTex = new Texture2D(64, 64, TextureFormat.RGBA32, false)
                {
                    name = "CargoRoverBrushed",
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Bilinear
                };
                for (int y = 0; y < 64; y++)
                {
                    for (int x = 0; x < 64; x++)
                    {
                        float stripe = Mathf.Sin(x * 0.9f) * 0.035f;
                        float grain = Mathf.PerlinNoise(x * 0.14f, y * 0.14f) * 0.05f;
                        float v = 0.68f + stripe + grain;
                        brushedTex.SetPixel(x, y, new Color(v, v, v * 1.01f, 1f));
                    }
                }
                brushedTex.Apply();
            }
            if (treadTex == null)
            {
                treadTex = new Texture2D(64, 64, TextureFormat.RGBA32, false)
                {
                    name = "CargoRoverTread",
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Bilinear
                };
                for (int y = 0; y < 64; y++)
                {
                    for (int x = 0; x < 64; x++)
                    {
                        float chev = Mathf.Abs(((x / 6 + y / 4) & 1) - 0.5f) * 0.12f;
                        float dust = (y < 18) ? 0.08f : 0f;
                        float v = 0.12f + chev + dust;
                        treadTex.SetPixel(x, y, new Color(v * 1.05f, v, v * 0.95f, 1f));
                    }
                }
                treadTex.Apply();
            }
        }

        static Material Lit(string name, Color c, float metallic, float smooth, Color? emission = null)
        {
            var m = TTShader.CreateLit(name);
            if (m == null) return null;
            m.enableInstancing = false;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (emission.HasValue && emission.Value.maxColorComponent > 0.001f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
            }
            return m;
        }

        static Material TexLit(string name, Color tint, Texture2D tex, float metallic, float smooth)
        {
            var m = Lit(name, tint, metallic, smooth);
            if (m != null && tex != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            }
            return m;
        }

        static Mesh BuildMesh()
        {
            var b = new Builder(SubCount);
            float halfW = WidthMeters * 0.5f - 0.18f;
            float deckZ0 = -2.15f;
            float deckZ1 = 0.65f;
            float deckY = 0.78f;

            // Lower skid rails & cross members.
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * halfW;
                b.Cylinder(Suspension, new Vector3(x, 0.34f, 0f), 0.07f, LengthMeters - 0.8f, 10, Vector3.forward);
            }
            for (int i = 0; i < 5; i++)
            {
                float z = Mathf.Lerp(deckZ0 + 0.5f, deckZ1 - 0.2f, i / 4f);
                b.Box(Suspension, new Vector3(0f, 0.28f, z), Quaternion.identity, new Vector3(WidthMeters - 0.5f, 0.08f, 0.1f));
            }

            // Rocker-bogie pairs (six wheels).
            float[] wheelZ = { 1.85f, 0f, -1.85f };
            for (int side = -1; side <= 1; side += 2)
            {
                float xRail = side * halfW;
                for (int wi = 0; wi < wheelZ.Length; wi++)
                {
                    float z = wheelZ[wi];
                    Vector3 hub = new Vector3(xRail, 0.48f, z);
                    b.Box(Suspension, hub, Quaternion.identity, new Vector3(0.22f, 0.12f, 0.38f));
                    Vector3 wheelCenter = new Vector3(xRail + side * 0.08f, WheelRadius, z);
                    b.Beam(Suspension, hub, wheelCenter + Vector3.up * 0.1f, 0.05f);
                    b.Wheel(Wheels, wheelCenter, WheelRadius, 0.44f, side);
                    b.DustSkirt(wheelCenter, side);
                }
            }

            // Front autonomous nose (electronics / battery) — no cab glass.
            float noseZ = 2.35f;
            b.Box(Chassis, new Vector3(0f, 0.62f, noseZ), Quaternion.identity, new Vector3(WidthMeters - 0.35f, 0.55f, 1.05f));
            b.Box(Chassis, new Vector3(0f, 0.95f, noseZ + 0.15f), Quaternion.identity, new Vector3(WidthMeters - 0.55f, 0.28f, 0.62f));
            b.Box(Trim, new Vector3(0f, 0.72f, noseZ + 0.48f), Quaternion.identity, new Vector3(WidthMeters - 0.2f, 0.12f, 0.08f)); // orange hazard band
            b.Box(NavyMark, new Vector3(-halfW + 0.12f, 0.55f, noseZ), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.45f, 0.04f, 1.0f));
            b.Box(NavyMark, new Vector3(halfW - 0.12f, 0.55f, noseZ), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.45f, 0.04f, 1.0f));

            // Lidar puck base, navcam bar, comms dish mast (mesh base — spinner is a child object).
            b.Cylinder(Chassis, new Vector3(0f, 1.38f, noseZ - 0.1f), 0.16f, 0.1f, 14, Vector3.up);
            b.Box(Glass, new Vector3(0f, 0.88f, noseZ + 0.52f), Quaternion.identity, new Vector3(0.42f, 0.08f, 0.12f));
            b.Cylinder(Suspension, new Vector3(0.22f, 1.05f, noseZ - 0.35f), 0.03f, 0.55f, 6, Vector3.up);
            b.Cylinder(Trim, new Vector3(0.22f, 1.42f, noseZ - 0.35f), 0.38f, 0.04f, 16, Vector3.up);

            // Headlights & autonomous beacon mast.
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (halfW - 0.25f);
                b.Box(Lamp, new Vector3(x, 0.62f, noseZ + 0.55f), Quaternion.identity, new Vector3(0.18f, 0.12f, 0.06f));
            }
            b.Cylinder(Suspension, new Vector3(-0.55f, 1.25f, noseZ - 0.2f), 0.025f, 0.75f, 6, Vector3.up);
            b.Sphere(Lamp, new Vector3(-0.55f, 1.68f, noseZ - 0.2f), 0.09f);

            // Flatbed deck & tie-down rails.
            b.Box(Deck, new Vector3(0f, deckY, (deckZ0 + deckZ1) * 0.5f), Quaternion.identity,
                new Vector3(WidthMeters - 0.08f, 0.1f, deckZ1 - deckZ0 + 0.35f));
            for (int i = 0; i < 9; i++)
            {
                float z = Mathf.Lerp(deckZ0, deckZ1, i / 8f);
                b.Box(Deck, new Vector3(0f, deckY + 0.055f, z), Quaternion.identity, new Vector3(WidthMeters - 0.25f, 0.03f, 0.06f));
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (halfW - 0.02f);
                b.Box(Trim, new Vector3(x, deckY + 0.22f, (deckZ0 + deckZ1) * 0.5f), Quaternion.identity,
                    new Vector3(0.06f, 0.22f, deckZ1 - deckZ0 + 0.1f));
            }
            // Corner bumpers.
            for (int q = 0; q < 4; q++)
            {
                float sx = (q & 1) == 0 ? -1f : 1f;
                float sz = (q & 2) == 0 ? deckZ0 : deckZ1;
                b.Box(Chassis, new Vector3(sx * (halfW - 0.05f), deckY - 0.05f, sz), Quaternion.identity, new Vector3(0.22f, 0.18f, 0.22f));
            }

            // Strapped cargo load (mixed).
            b.Box(Cargo, new Vector3(-0.55f, deckY + 0.42f, -0.35f), Quaternion.identity, new Vector3(0.95f, 0.75f, 0.85f)); // ore bin
            b.Box(Cargo, new Vector3(0.55f, deckY + 0.35f, 0.25f), Quaternion.Euler(0f, 8f, 0f), new Vector3(1.05f, 0.55f, 0.95f)); // crate
            b.Box(Cargo, new Vector3(0f, deckY + 0.48f, -1.1f), Quaternion.identity, new Vector3(1.15f, 0.62f, 0.72f)); // insulated canister
            b.Box(Trim, new Vector3(0f, deckY + 0.82f, -0.35f), Quaternion.identity, new Vector3(1.0f, 0.04f, 0.04f)); // strap
            b.Box(Trim, new Vector3(0.55f, deckY + 0.62f, 0.25f), Quaternion.Euler(0f, 8f, 0f), new Vector3(1.08f, 0.03f, 0.03f));
            b.Box(Trim, new Vector3(-0.55f, deckY + 0.82f, -0.35f), Quaternion.identity, new Vector3(0.98f, 0.05f, 0.05f));

            // Rear power module & expedition marking.
            b.Box(Chassis, new Vector3(0f, 0.58f, deckZ0 - 0.45f), Quaternion.identity, new Vector3(WidthMeters - 0.4f, 0.42f, 0.55f));
            b.Box(Trim, new Vector3(0f, 0.78f, deckZ0 - 0.65f), Quaternion.identity, new Vector3(1.4f, 0.08f, 0.06f));

            return b.ToMesh("CargoRoverFlatbed");
        }

        sealed class Builder
        {
            readonly List<Vector3> v = new List<Vector3>();
            readonly List<Vector3> n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<int>[] t;

            public Builder(int subs)
            {
                t = new List<int>[subs];
                for (int i = 0; i < subs; i++) t[i] = new List<int>();
            }

            public void Box(int sub, Vector3 center, Quaternion q, Vector3 half)
            {
                Vector3 X = q * Vector3.right * half.x, Y = q * Vector3.up * half.y, Z = q * Vector3.forward * half.z;
                Face(sub, center + X, Y, Z, q * Vector3.right);
                Face(sub, center - X, Y, Z, -(q * Vector3.right));
                Face(sub, center + Y, X, Z, q * Vector3.up);
                Face(sub, center - Y, X, Z, -(q * Vector3.up));
                Face(sub, center + Z, X, Y, q * Vector3.forward);
                Face(sub, center - Z, X, Y, -(q * Vector3.forward));
            }

            void Face(int sub, Vector3 c, Vector3 u, Vector3 w, Vector3 nn)
            {
                Quad(sub, c - u - w, c + u - w, c + u + w, c - u + w, nn);
            }

            void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 nn)
            {
                Tri(sub, a, b, c, nn);
                Tri(sub, a, c, d, nn);
            }

            void Tri(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 nn)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), nn) < 0f) (b, c) = (c, b);
                int i0 = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                n.Add(nn); n.Add(nn); n.Add(nn);
                uv.Add(new Vector2(a.x + a.z, a.y));
                uv.Add(new Vector2(b.x + b.z, b.y));
                uv.Add(new Vector2(c.x + c.z, c.y));
                t[sub].Add(i0); t[sub].Add(i0 + 1); t[sub].Add(i0 + 2);
            }

            public void Beam(int sub, Vector3 a, Vector3 b, float half)
            {
                Vector3 dir = b - a;
                float len = dir.magnitude;
                if (len < 0.001f) return;
                Box(sub, (a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, dir / len), new Vector3(half, len * 0.5f, half));
            }

            public void Cylinder(int sub, Vector3 center, float radius, float height, int segments, Vector3 axis)
            {
                axis.Normalize();
                Quaternion align = Quaternion.FromToRotation(Vector3.up, axis);
                float half = height * 0.5f;
                int ring = v.Count;
                for (int i = 0; i < segments; i++)
                {
                    float ang = (Mathf.PI * 2f * i) / segments;
                    Vector3 radial = align * new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
                    Vector3 norm = radial.normalized;
                    v.Add(center + axis * half + radial);
                    v.Add(center - axis * half + radial);
                    n.Add(norm); n.Add(norm);
                    uv.Add(new Vector2(ang, 1f)); uv.Add(new Vector2(ang, 0f));
                }
                for (int i = 0; i < segments; i++)
                {
                    int i0 = ring + i * 2;
                    int i1 = ring + ((i + 1) % segments) * 2;
                    t[sub].Add(i0); t[sub].Add(i1); t[sub].Add(i0 + 1);
                    t[sub].Add(i1); t[sub].Add(i1 + 1); t[sub].Add(i0 + 1);
                }
                AddCap(sub, center + axis * half, axis, radius, segments, align);
                AddCap(sub, center - axis * half, -axis, radius, segments, align);
            }

            void AddCap(int sub, Vector3 center, Vector3 normal, float radius, int segments, Quaternion align)
            {
                int hub = v.Count;
                v.Add(center); n.Add(normal); uv.Add(new Vector2(0.5f, 0.5f));
                int rim = v.Count;
                for (int i = 0; i < segments; i++)
                {
                    float a = (Mathf.PI * 2f * i) / segments;
                    Vector3 radial = align * new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                    v.Add(center + radial);
                    n.Add(normal);
                    uv.Add(new Vector2(Mathf.Cos(a) * 0.5f + 0.5f, Mathf.Sin(a) * 0.5f + 0.5f));
                }
                bool flip = Vector3.Dot(normal, align * Vector3.up) < 0f;
                for (int i = 0; i < segments; i++)
                {
                    int a = rim + i;
                    int b = rim + (i + 1) % segments;
                    if (flip) { t[sub].Add(hub); t[sub].Add(b); t[sub].Add(a); }
                    else { t[sub].Add(hub); t[sub].Add(a); t[sub].Add(b); }
                }
            }

            public void Sphere(int sub, Vector3 center, float radius)
            {
                Cylinder(sub, center, radius, radius * 2f, 12, Vector3.up);
            }

            public void Wheel(int sub, Vector3 center, float radius, float width, int side)
            {
                int segments = 20;
                Quaternion roll = Quaternion.Euler(0f, 0f, 90f);
                float half = width * 0.5f;
                int ring = v.Count;
                for (int i = 0; i < segments; i++)
                {
                    float ang = (Mathf.PI * 2f * i) / segments;
                    Vector3 radial = new Vector3(0f, Mathf.Cos(ang), Mathf.Sin(ang)) * radius;
                    Vector3 norm = new Vector3(0f, Mathf.Cos(ang), Mathf.Sin(ang));
                    v.Add(center + Vector3.right * half + radial);
                    v.Add(center - Vector3.right * half + radial);
                    n.Add(norm); n.Add(norm);
                    uv.Add(new Vector2(i / (float)segments, 1f)); uv.Add(new Vector2(i / (float)segments, 0f));
                }
                for (int i = 0; i < segments; i++)
                {
                    int i0 = ring + i * 2;
                    int i1 = ring + ((i + 1) % segments) * 2;
                    t[sub].Add(i0); t[sub].Add(i0 + 1); t[sub].Add(i1);
                    t[sub].Add(i1); t[sub].Add(i0 + 1); t[sub].Add(i1 + 1);
                }
                float hubR = radius * 0.38f;
                // Hub caps lie in YZ (axle along X); cap rim math uses XZ with a +90° Z twist.
                Quaternion hubAlign = Quaternion.AngleAxis(90f, Vector3.forward);
                AddCap(Suspension, center + Vector3.right * half, Vector3.right, hubR, segments, hubAlign);
                AddCap(Suspension, center - Vector3.right * half, -Vector3.right, hubR, segments, hubAlign);
                // Tread grousers.
                for (int g = 0; g < 10; g++)
                {
                    float ang = g * Mathf.PI * 2f / 10f;
                    Vector3 outW = new Vector3(0f, Mathf.Cos(ang), Mathf.Sin(ang)) * (radius + 0.03f);
                    Box(sub, center + outW, roll, new Vector3(0.04f, 0.05f, 0.09f));
                }
            }

            public void DustSkirt(Vector3 wheelCenter, int side)
            {
                // Lower rocker fairings (wheel submesh uses dusty tread albedo).
                Box(Wheels, wheelCenter + new Vector3(side * 0.15f, 0.22f, 0f), Quaternion.identity,
                    new Vector3(0.55f, 0.18f, 0.65f));
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(v);
                mesh.SetNormals(n);
                mesh.SetUVs(0, uv);
                mesh.subMeshCount = t.Length;
                for (int i = 0; i < t.Length; i++) mesh.SetTriangles(t[i], i);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }

    /// <summary>Spins the lidar puck on parked / convoy cargo rovers.</summary>
    public sealed class CargoRoverLidarSpin : MonoBehaviour
    {
        static Mesh discMesh;
        static Material discMat;

        void OnEnable()
        {
            if (GetComponent<MeshFilter>() != null) return;
            EnsureDisc();
            var mf = gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = discMesh;
            var mr = gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = discMat;
        }

        void Update()
        {
            transform.Rotate(Vector3.up, 120f * GameDevTV.RTS.MainGame.MainGameTimeLapse.GameDelta, Space.Self);
        }

        static void EnsureDisc()
        {
            if (discMesh != null) return;
            discMesh = new Mesh { name = "LidarPuck" };
            const int seg = 16;
            var verts = new Vector3[seg + 1];
            var tris = new int[seg * 3];
            verts[0] = Vector3.zero;
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                verts[i + 1] = new Vector3(Mathf.Cos(a) * 0.14f, 0.05f, Mathf.Sin(a) * 0.14f);
                tris[i * 3] = 0;
                tris[i * 3 + 1] = (i + 1) % seg + 1;
                tris[i * 3 + 2] = i + 1;
            }
            discMesh.vertices = verts;
            discMesh.triangles = tris;
            discMesh.RecalculateNormals();
            discMat = GameDevTV.RTS.Utilities.TTShader.CreateLit("CargoRoverLidar");
            if (discMat != null)
            {
                discMat.SetColor("_BaseColor", new Color(0.08f, 0.14f, 0.34f));
                discMat.SetFloat("_Metallic", 0.35f);
                discMat.SetFloat("_Smoothness", 0.55f);
            }
        }
    }
}