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

        /// <summary>HGW-329: Home Camp flatbed parking spot in Starship-local metres (airlock side is -Z; hull radius 4.5, lift tower outer face -6.6).</summary>
        public const float HomeParkX = -3f, HomeParkZ = -11.5f;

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
                // HGW-329 (Brian 2026-12-24): "The vehicles need to sit outside the starship not inside it."
                // Place the spot straight in the Starship's own frame, on the airlock / crew-lift side (-Z), past the
                // hull radius and the lift tower, instead of the old door-to-lift cross product that tilted back into the hull.
                var f = StarshipCommandPostMesh.ShipFrame(commandPost);
                if (f == null) f = commandPost;
                Vector3 m = new Vector3(HomeParkX, 0f, HomeParkZ);
                worldPosition = f.TransformPoint(new Vector3(-m.x, m.y, -m.z) * StarshipCommandPostMesh.MeterToLocal);
                worldPosition.y = ColonyTileGrid.SampleGroundY(worldPosition);
                Vector3 along = f.TransformDirection(Vector3.left); // ship-local +X in world
                along.y = 0f;
                if (along.sqrMagnitude < 0.0001f) along = Vector3.right;
                along.Normalize();
                yawDegrees = Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg;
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

            var custom = MarsCustomVehicleLibrary.SpawnVehicle(root.transform, "veh_cargo_flatbed", Vector3.zero, 0f, 2.2f, "Body");
            if (custom == null)
            {
                var body = new GameObject("Body");
                body.transform.SetParent(root.transform, false);
                var mf = body.AddComponent<MeshFilter>();
                mf.sharedMesh = SharedMesh;
                var mr = body.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                mr.sharedMaterials = SharedMaterials;

                var lidar = new GameObject("LidarPuck");
                lidar.transform.SetParent(root.transform, false);
                lidar.transform.localPosition = new Vector3(0f, 1.425f, 2.02f);
                lidar.AddComponent<CargoRoverLidarSpin>();
            }

            if (snapToGround) SnapToGround(root.transform, SharedMesh);
            return root;
        }

        // HGW-253 (2026-12-19): the parked outpost flatbed was a child of the raised OutpostHubVisual at local
        // (4.6, 0, 0.4), which left part of it hanging past the raised pad / foundation skirt in midair over the lower slope,
        // level with the pad instead of on the terrain. Park it wholly outside the skirt on the bare Martian terrain, nose
        // outward, and seat it on its six wheel contacts so it follows the slope (pitch / roll) with the treads touching.
        public const float OutpostCommandCenterSkirtRadius = 5.0f;
        const float OutpostParkGap = 0.2f;

        /// <summary>World wheel-contact points (local y = 0 under each of the six wheels), in rover-root local metres.</summary>
        static Vector3[] WheelContactsLocal()
        {
            var pts = new Vector3[WheelZ.Length * 2];
            int i = 0;
            for (int side = -1; side <= 1; side += 2)
                foreach (float z in WheelZ)
                    pts[i++] = new Vector3(side * WheelX, 0f, z);
            return pts;
        }

        /// <summary>Place and ground the parked Command Center flatbed (child of the hub root) on the terrain outside the skirt.</summary>
        public static void SeatOutpostCommandCenterRover(Transform rover, Transform hub, float skirtRadius)
        {
            if (rover == null || hub == null) return;
            Mesh mesh = SharedMesh;
            Bounds mb = mesh.bounds;
            float s = Mathf.Abs(rover.lossyScale.x) > 0.001f ? Mathf.Abs(rover.lossyScale.x) : GameUnitsPerMetre;
            // Hub world-upright frame (hub yaw only).
            Quaternion hubYaw = Quaternion.Euler(0f, hub.eulerAngles.y, 0f);
            Vector3 dirLocal = new Vector3(OutpostRoverBesideCommandCenter.x, 0f, OutpostRoverBesideCommandCenter.z).normalized;
            Vector3 dir = hubYaw * dirLocal; dir.y = 0f; dir.Normalize();
            Quaternion yawRot = Quaternion.LookRotation(dir, Vector3.up); // nose (+Z) points outward
            Vector3 hc = hub.position;

            // Furthest reach of the mesh behind its pivot, projected back toward the hub, plus the wheel track.
            float back = Mathf.Max(-mb.min.z, 0f) * s;
            float dist = skirtRadius + OutpostParkGap + back;

            Vector3[] contacts = WheelContactsLocal();
            // Keep every wheel contact outside the skirt radius (iterate: moving out changes nothing else).
            for (int it = 0; it < 4; it++)
            {
                Vector3 c = hc + dir * dist;
                float worst = 0f;
                foreach (var lp in contacts)
                {
                    Vector3 wp = c + yawRot * (lp * s);
                    float dx = wp.x - hc.x, dz = wp.z - hc.z;
                    float r = Mathf.Sqrt(dx * dx + dz * dz);
                    if (r < skirtRadius + OutpostParkGap * 0.5f)
                    {
                        // push outward along dir by the radial deficit (approx.)
                        worst = Mathf.Max(worst, (skirtRadius + OutpostParkGap * 0.5f) - r);
                    }
                }
                if (worst <= 0.001f) break;
                dist += worst + 0.02f;
            }

            Vector3 centre = hc + dir * dist;
            centre.y = 0f;

            // Fit the terrain under the six contacts: heights at front / middle / rear axle and left / right.
            float front = 0f, rear = 0f, left = 0f, right = 0f;
            int nl = 0, nr = 0;
            for (int i = 0; i < contacts.Length; i++)
            {
                Vector3 wp = centre + yawRot * (contacts[i] * s);
                float hi = ColonyTileGrid.SampleTerrainY(wp);
                if (contacts[i].z > 0.1f) front += hi;
                if (contacts[i].z < -0.1f) rear += hi;
                if (contacts[i].x < 0f) { left += hi; nl++; } else { right += hi; nr++; }
            }
            front *= 0.5f; rear *= 0.5f; left /= Mathf.Max(1, nl); right /= Mathf.Max(1, nr);
            float wheelBase = (WheelZ[0] - WheelZ[WheelZ.Length - 1]) * s;
            float track = 2f * WheelX * s;
            float pitch = -Mathf.Atan2(front - rear, wheelBase) * Mathf.Rad2Deg;   // +pitch = nose down
            float roll = Mathf.Atan2(right - left, track) * Mathf.Rad2Deg;          // +roll = right side up
            pitch = Mathf.Clamp(pitch, -20f, 20f);
            roll = Mathf.Clamp(roll, -20f, 20f);
            Quaternion rot = yawRot * Quaternion.Euler(pitch, 0f, roll);

            // Height: no tread sinks into the terrain; on the fitted slope every wheel then touches.
            float y = float.NegativeInfinity;
            for (int i = 0; i < contacts.Length; i++)
            {
                Vector3 wp = centre + rot * (contacts[i] * s);
                float g = ColonyTileGrid.SampleTerrainY(new Vector3(wp.x, 0f, wp.z));
                y = Mathf.Max(y, g - (wp.y - centre.y));
            }
            // Mesh parts below the tread line (none by design) would also be lifted.
            float minY = mb.min.y * s;
            if (minY < -0.001f) y -= minY;
            rover.SetPositionAndRotation(new Vector3(centre.x, y, centre.z), rot);
        }

        /// <summary>Keep the flatbed parked on the unbuilt outpost landing pad sitting level on the pad deck.</summary>
        public static void SeatOutpostLandingPadRover(Transform rover, bool pressurizedOnPad = false)
        {
            if (rover == null || rover.parent == null) return;
            Vector3 lp = rover.localPosition;
            // HGW-254: with the pressurized rover back on its old pad spot (0.6, 0.27, -1.9), the flatbed parks on the
            // beacon side of the pad instead, clear of the rover, the supply module, the beacon and the hopper spot.
            if (pressurizedOnPad)
            {
                Vector3 slot = MainGamePressurizedRoverMesh.FlatbedLandingPadWithRover;
                lp.x = slot.x;
                lp.z = slot.z;
            }
            if (Mathf.Abs(lp.y - OutpostPadDeckLocalY) > 0.002f)
            {
                lp.y = OutpostPadDeckLocalY;
                rover.localPosition = lp;
            }
            Quaternion want = Quaternion.Euler(0f, 90f, 0f);
            if (Quaternion.Angle(rover.localRotation, want) > 0.1f) rover.localRotation = want;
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
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (emission.HasValue && emission.Value.maxColorComponent > 0.001f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissiveColor", emission.Value);
            }
            return m;
        }

        static Material TexLit(string name, Color tint, Texture2D tex, float metallic, float smooth)
        {
            var m = Lit(name, tint, metallic, smooth);
            if (m != null && tex != null)
            {
                if (m.HasProperty("_UnlitColorMap")) m.SetTexture("_UnlitColorMap", tex);
                else if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", tex);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            }
            return m;
        }

        // Wheel layout (metres). Tread outer radius = WheelRadius, so the tread touches local y = 0.
        const float WheelX = 1.02f;          // wheel centre offset from centreline
        const float WheelHalfWidth = 0.19f;
        static readonly float[] WheelZ = { 1.8f, 0f, -1.8f };

        static Mesh BuildMesh()
        {
            var b = new Builder(SubCount);
            const float R = WheelRadius;
            float deckY = 0.92f;          // deck plate centre
            float deckTop = deckY + 0.04f;
            float deckZ0 = -2.25f, deckZ1 = 1.05f;

            // ---------- Chassis: armoured belly tub, chamfered bumpers ----------
            b.Box(Suspension, new Vector3(0f, 0.56f, -0.35f), Quaternion.identity, new Vector3(0.775f, 0.17f, 1.95f));
            b.Box(Chassis, new Vector3(0f, 0.80f, -0.35f), Quaternion.identity, new Vector3(0.975f, 0.08f, 2.15f));
            // Front armoured bumper with chamfered lower lip and orange hazard band.
            b.Box(Chassis, new Vector3(0f, 0.62f, 2.36f), Quaternion.identity, new Vector3(1.025f, 0.2f, 0.13f));
            b.Box(Chassis, new Vector3(0f, 0.40f, 2.30f), Quaternion.Euler(-38f, 0f, 0f), new Vector3(1f, 0.05f, 0.15f));
            b.Box(Trim, new Vector3(0f, 0.66f, 2.50f), Quaternion.identity, new Vector3(0.95f, 0.035f, 0.01f));
            for (int side = -1; side <= 1; side += 2)
                b.Box(Chassis, new Vector3(side * 1.0f, 0.62f, 2.30f), Quaternion.Euler(0f, side * 32f, 0f), new Vector3(0.11f, 0.19f, 0.15f));
            // Rear bumper.
            b.Box(Chassis, new Vector3(0f, 0.62f, -2.50f), Quaternion.identity, new Vector3(1.025f, 0.19f, 0.1f));
            b.Box(Trim, new Vector3(0f, 0.66f, -2.61f), Quaternion.identity, new Vector3(0.8f, 0.03f, 0.01f));
            // Side rock guards / sill plates between the wheels.
            for (int side = -1; side <= 1; side += 2)
            {
                b.Box(NavyMark, new Vector3(side * 0.80f, 0.52f, 0.9f), Quaternion.identity, new Vector3(0.02f, 0.11f, 0.55f));
                b.Box(NavyMark, new Vector3(side * 0.80f, 0.52f, -0.9f), Quaternion.identity, new Vector3(0.02f, 0.11f, 0.55f));
            }

            // ---------- Six-wheel rocker-bogie suspension ----------
            for (int side = -1; side <= 1; side += 2)
            {
                float xa = side * 0.84f;          // suspension arms sit just inboard of the wheels
                Vector3 pivot = new Vector3(xa, 0.98f, 0.55f);
                Vector3 bogiePivot = new Vector3(xa, 0.72f, -0.9f);
                b.Beam(Suspension, pivot, new Vector3(xa, R + 0.04f, WheelZ[0]), 0.045f);
                b.Beam(Suspension, pivot, bogiePivot, 0.045f);
                b.Beam(Suspension, bogiePivot, new Vector3(xa, R + 0.04f, WheelZ[1]), 0.04f);
                b.Beam(Suspension, bogiePivot, new Vector3(xa, R + 0.04f, WheelZ[2]), 0.04f);
                b.Cylinder(Suspension, pivot, 0.06f, 0.16f, 10, Vector3.right);
                b.Cylinder(Suspension, bogiePivot, 0.05f, 0.14f, 10, Vector3.right);
                for (int wi = 0; wi < WheelZ.Length; wi++)
                {
                    float z = WheelZ[wi];
                    Vector3 wc = new Vector3(side * WheelX, R, z);
                    b.Cylinder(Suspension, new Vector3(side * 0.84f, R, z), 0.11f, 0.16f, 12, Vector3.right);
                    b.Cylinder(Suspension, new Vector3(side * 0.90f, R, z), 0.05f, 0.14f, 8, Vector3.right);
                    b.Wheel(Wheels, wc, R, WheelHalfWidth * 2f, side);
                    // Fender over each wheel (three plates following the tyre).
                    float fx = side * WheelX;
                    b.Box(Chassis, new Vector3(fx, R + R + 0.05f, z), Quaternion.identity, new Vector3(0.22f, 0.0175f, 0.23f));
                    b.Box(Chassis, new Vector3(fx, R + R * 0.78f, z + R * 0.86f), Quaternion.Euler(48f, 0f, 0f), new Vector3(0.22f, 0.0175f, 0.17f));
                    b.Box(Chassis, new Vector3(fx, R + R * 0.78f, z - R * 0.86f), Quaternion.Euler(-48f, 0f, 0f), new Vector3(0.22f, 0.0175f, 0.17f));
                }
            }
            b.Cylinder(Suspension, new Vector3(0f, 0.98f, 0.55f), 0.05f, 1.7f, 8, Vector3.right); // differential cross shaft

            // ---------- Front autonomous sensor deck ----------
            b.Box(Chassis, new Vector3(0f, 1.06f, 1.72f), Quaternion.identity, new Vector3(0.925f, 0.12f, 0.55f));
            b.Box(NavyMark, new Vector3(0f, 1.19f, 1.72f), Quaternion.identity, new Vector3(0.935f, 0.02f, 0.56f));
            b.Box(Chassis, new Vector3(0f, 1.02f, 2.26f), Quaternion.Euler(32f, 0f, 0f), new Vector3(0.9f, 0.08f, 0.11f));
            // Forward LiDAR / camera sensor mast.
            b.Box(Suspension, new Vector3(0f, 1.30f, 2.02f), Quaternion.identity, new Vector3(0.11f, 0.09f, 0.11f));
            b.Cylinder(Chassis, new Vector3(0f, 1.30f, 2.02f), 0.07f, 0.42f, 10, Vector3.up);
            b.Box(Glass, new Vector3(0f, 1.50f, 2.10f), Quaternion.identity, new Vector3(0.15f, 0.05f, 0.025f)); // stereo navcams
            b.Cylinder(Suspension, new Vector3(0f, 1.40f, 2.02f), 0.15f, 0.05f, 14, Vector3.up); // lidar base (spinner sits on top)
            // Amber / white LED lightbar across the front of the sensor deck.
            b.Box(Suspension, new Vector3(0f, 1.22f, 2.22f), Quaternion.identity, new Vector3(0.6f, 0.035f, 0.04f));
            for (int i = -2; i <= 2; i++)
                b.Box(i % 2 == 0 ? Lamp : Trim, new Vector3(i * 0.22f, 1.225f, 2.265f), Quaternion.identity, new Vector3(0.08f, 0.0225f, 0.0075f));
            // Headlights low on the bumper, comms dish on a short mast, autonomy beacon.
            for (int side = -1; side <= 1; side += 2)
                b.Cylinder(Lamp, new Vector3(side * 0.72f, 0.66f, 2.50f), 0.08f, 0.03f, 12, Vector3.forward);
            b.Cylinder(Suspension, new Vector3(-0.62f, 1.42f, 1.45f), 0.025f, 0.45f, 6, Vector3.up);
            b.Cylinder(Chassis, new Vector3(-0.62f, 1.66f, 1.45f), 0.24f, 0.04f, 16, Vector3.up + Vector3.forward * 0.35f);
            b.Cylinder(Suspension, new Vector3(0.66f, 1.42f, 1.40f), 0.02f, 0.44f, 6, Vector3.up);
            b.Sphere(Trim, new Vector3(0.66f, 1.67f, 1.40f), 0.07f);

            // ---------- Ribbed flatbed cargo deck ----------
            b.Box(Deck, new Vector3(0f, deckY, (deckZ0 + deckZ1) * 0.5f), Quaternion.identity,
                new Vector3(1.15f, 0.04f, (deckZ1 - deckZ0) * 0.5f));
            for (int i = 0; i < 12; i++)
            {
                float z = Mathf.Lerp(deckZ0 + 0.1f, deckZ1 - 0.1f, i / 11f);
                b.Box(Suspension, new Vector3(0f, deckTop + 0.012f, z), Quaternion.identity, new Vector3(1.07f, 0.0125f, 0.025f));
            }
            for (int side = -1; side <= 1; side += 2)
            {
                b.Box(Chassis, new Vector3(side * 1.15f, deckY + 0.05f, (deckZ0 + deckZ1) * 0.5f), Quaternion.identity,
                    new Vector3(0.025f, 0.09f, (deckZ1 - deckZ0) * 0.5f));
                b.Box(Trim, new Vector3(side * 1.18f, deckY + 0.12f, (deckZ0 + deckZ1) * 0.5f), Quaternion.identity,
                    new Vector3(0.006f, 0.02f, (deckZ1 - deckZ0) * 0.5f));
                for (int k = 0; k < 4; k++)
                {
                    float z = Mathf.Lerp(deckZ0 + 0.25f, deckZ1 - 0.25f, k / 3f);
                    b.Box(Suspension, new Vector3(side * 1.08f, deckTop + 0.03f, z), Quaternion.identity, new Vector3(0.04f, 0.025f, 0.02f));
                }
            }
            b.Box(Chassis, new Vector3(0f, deckTop + 0.22f, deckZ1 + 0.02f), Quaternion.identity, new Vector3(1.15f, 0.22f, 0.025f));

            // ---------- Secured cargo: pressurized pods and strapped supply crates ----------
            for (int side = -1; side <= 1; side += 2)
            {
                float px = side * 0.56f;
                b.Cylinder(Chassis, new Vector3(px, deckTop + 0.36f, -1.35f), 0.33f, 1.55f, 16, Vector3.forward);
                b.Sphere(Chassis, new Vector3(px, deckTop + 0.36f, -0.575f), 0.30f);
                b.Sphere(Chassis, new Vector3(px, deckTop + 0.36f, -2.125f), 0.30f);
                b.Cylinder(NavyMark, new Vector3(px, deckTop + 0.36f, -1.35f), 0.335f, 0.18f, 16, Vector3.forward);
                for (int k = 0; k < 2; k++)
                    b.Box(Suspension, new Vector3(px, deckTop + 0.05f, -1.35f + (k == 0 ? -0.5f : 0.5f)), Quaternion.identity, new Vector3(0.25f, 0.05f, 0.07f));
                for (int k = 0; k < 2; k++)
                    b.Cylinder(Trim, new Vector3(px, deckTop + 0.36f, -1.35f + (k == 0 ? -0.42f : 0.42f)), 0.35f, 0.05f, 16, Vector3.forward);
            }
            b.Box(Cargo, new Vector3(-0.55f, deckTop + 0.30f, 0.35f), Quaternion.identity, new Vector3(0.475f, 0.3f, 0.475f));
            b.Box(NavyMark, new Vector3(-0.55f, deckTop + 0.61f, 0.35f), Quaternion.identity, new Vector3(0.49f, 0.02f, 0.49f));
            b.Box(Trim, new Vector3(-0.55f, deckTop + 0.30f, 0.35f), Quaternion.identity, new Vector3(0.485f, 0.05f, 0.03f));
            b.Box(Trim, new Vector3(-0.55f, deckTop + 0.30f, 0.35f), Quaternion.identity, new Vector3(0.03f, 0.31f, 0.485f));
            b.Box(Cargo, new Vector3(0.52f, deckTop + 0.26f, 0.30f), Quaternion.Euler(0f, 9f, 0f), new Vector3(0.45f, 0.26f, 0.425f));
            b.Box(NavyMark, new Vector3(0.52f, deckTop + 0.53f, 0.30f), Quaternion.Euler(0f, 9f, 0f), new Vector3(0.465f, 0.02f, 0.44f));
            b.Box(Trim, new Vector3(0.52f, deckTop + 0.26f, 0.30f), Quaternion.Euler(0f, 9f, 0f), new Vector3(0.46f, 0.03f, 0.435f));
            b.Box(Cargo, new Vector3(0.50f, deckTop + 0.72f, 0.28f), Quaternion.Euler(0f, -6f, 0f), new Vector3(0.31f, 0.18f, 0.3f));
            b.Box(Trim, new Vector3(0.50f, deckTop + 0.72f, 0.28f), Quaternion.Euler(0f, -6f, 0f), new Vector3(0.32f, 0.025f, 0.025f));

            // ---------- Rear power pack: battery housing, radiator fins, small solar panel ----------
            b.Box(Chassis, new Vector3(0f, 0.98f, -2.40f), Quaternion.identity, new Vector3(0.85f, 0.15f, 0.11f));
            for (int i = 0; i < 7; i++)
                b.Box(Suspension, new Vector3(-0.66f + i * 0.22f, 1.02f, -2.55f), Quaternion.identity, new Vector3(0.015f, 0.13f, 0.06f));
            b.Box(NavyMark, new Vector3(0f, 1.16f, -2.38f), Quaternion.Euler(-12f, 0f, 0f), new Vector3(0.75f, 0.015f, 0.15f));
            for (int side = -1; side <= 1; side += 2)
                b.Box(Trim, new Vector3(side * 0.88f, 0.66f, -2.61f), Quaternion.identity, new Vector3(0.08f, 0.04f, 0.01f));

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

            /// <summary>Knobby Mars wheel: ribbed cylindrical tyre, chevron grousers across the tread (outer radius = radius,
            /// so the tread bottom is exactly centre.y - radius), raised rims and a metallic hub.</summary>
            public void Wheel(int sub, Vector3 center, float radius, float width, int side)
            {
                int segments = 28;
                float half = width * 0.5f;
                float tyreR = radius - 0.035f;
                int ring = v.Count;
                for (int i = 0; i < segments; i++)
                {
                    float ang = (Mathf.PI * 2f * i) / segments;
                    Vector3 radial = new Vector3(0f, Mathf.Cos(ang), Mathf.Sin(ang));
                    v.Add(center + Vector3.right * half + radial * tyreR);
                    v.Add(center - Vector3.right * half + radial * tyreR);
                    n.Add(radial); n.Add(radial);
                    uv.Add(new Vector2(i / (float)segments, 1f)); uv.Add(new Vector2(i / (float)segments, 0f));
                }
                for (int i = 0; i < segments; i++)
                {
                    int i0 = ring + i * 2;
                    int i1 = ring + ((i + 1) % segments) * 2;
                    t[sub].Add(i0); t[sub].Add(i0 + 1); t[sub].Add(i1);
                    t[sub].Add(i1); t[sub].Add(i0 + 1); t[sub].Add(i1 + 1);
                }
                Quaternion hubAlign = Quaternion.AngleAxis(90f, Vector3.forward);
                AddCap(sub, center + Vector3.right * half, Vector3.right, tyreR, segments, hubAlign);
                AddCap(sub, center - Vector3.right * half, -Vector3.right, tyreR, segments, hubAlign);
                float rimR = radius * 0.62f;
                AddCap(Suspension, center + Vector3.right * (half + 0.012f), Vector3.right, rimR, segments, hubAlign);
                AddCap(Suspension, center - Vector3.right * (half + 0.012f), -Vector3.right, rimR, segments, hubAlign);
                float hubR = radius * 0.26f;
                Cylinder(Chassis, center + Vector3.right * side * (half + 0.02f), hubR, 0.05f, 12, Vector3.right);
                int grousers = 18;
                for (int g = 0; g < grousers; g++)
                {
                    float ang = g * Mathf.PI * 2f / grousers;
                    Vector3 radial = new Vector3(0f, Mathf.Cos(ang), Mathf.Sin(ang));
                    Quaternion q = Quaternion.AngleAxis(-ang * Mathf.Rad2Deg, Vector3.right);
                    float gr = radius - 0.02f;
                    Box(sub, center + radial * gr + Vector3.right * half * 0.5f, q * Quaternion.Euler(0f, 22f, 0f), new Vector3(half * 0.5f + 0.005f, 0.02f, 0.035f));
                    Box(sub, center + radial * gr - Vector3.right * half * 0.5f, q * Quaternion.Euler(0f, -22f, 0f), new Vector3(half * 0.5f + 0.005f, 0.02f, 0.035f));
                }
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