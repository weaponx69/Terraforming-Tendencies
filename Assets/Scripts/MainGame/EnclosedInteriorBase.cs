using System.Collections.Generic;
using GameDevTV.RTS.Units;
using UnityEngine;
using M = GameDevTV.RTS.MainGame.InteriorMats;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Shared hard-sci-fi base class for fully enclosed rectangular Martian facility interiors (NO cutaways).
    /// Builds a watertight pressurized room: raised deck floor with navy perimeter trim, ribbed composite walls,
    /// structural ceiling trusses with overhead LED strips, and a pressurized airlock bulkhead on the far (+z) wall.
    /// Subclasses override <see cref="BuildProps"/> to furnish each building's distinct machinery, consoles, tanks,
    /// and work zones. Interior metres; +z = far wall (airlock side), -z = near wall (camera entry side).
    /// </summary>
    public abstract class EnclosedRectInteriorBase : IBuildingInteriorLayout, IEnclosedInteriorLayout
    {
        public abstract string BuildingName { get; }
        public virtual string DisplayName => BuildingName;
        public virtual string MenuName => DisplayName;
        public virtual InteriorCrew Crew => InteriorCrew.Residents;
        public abstract string Hint { get; }

        /// <summary>Half-width (X), half-depth (Z), floor elevation, ceiling height, and wall thickness in interior metres.</summary>
        protected virtual float HX => 4.4f;
        protected virtual float HZ => 3.2f;
        protected virtual float FY => 0.08f;
        protected virtual float Ceil => 3.4f;
        protected virtual float Thick => 0.14f;
        protected virtual float AirlockX => 0f;
        protected virtual Color LightColor => new Color(0.95f, 0.93f, 0.88f);
        protected virtual float LightIntensity => 1.9f;
        protected virtual int WallMat => M.Panel;
        protected virtual int FloorMat => M.Floor;
        protected virtual int AccentMat => M.Navy;

        protected float IX => HX - Thick;
        protected float IZ => HZ - Thick;

        public float FloorY => FY;
        public float ViewRadius => Mathf.Sqrt(HX * HX + HZ * HZ) + 0.5f;

        protected abstract InteriorSpot[] Spots { get; }

        public int SpotCount => Spots.Length;

        public InteriorSpot Spot(int index)
        {
            var arr = Spots;
            return arr[Mathf.Clamp(index, 0, arr.Length - 1)];
        }

        public virtual IEnumerable<int> SpotOrder(bool wantsBed, bool clockRunning)
        {
            var arr = Spots;
            // When clock is running, prefer seated workstations first; when paused, stand spots first.
            for (int i = 0; i < arr.Length; i++)
                if (clockRunning ? arr[i].IsSeat : !arr[i].IsSeat) yield return i;
            for (int i = 0; i < arr.Length; i++)
                if (clockRunning ? !arr[i].IsSeat : arr[i].IsSeat) yield return i;
        }

        public virtual Vector3 ClampWalk(Vector3 localPos)
        {
            float mx = IX - 0.38f, mz = IZ - 0.38f;
            localPos.x = Mathf.Clamp(localPos.x, -mx, mx);
            localPos.z = Mathf.Clamp(localPos.z, -mz, mz);
            localPos.y = FY;
            return localPos;
        }

        public virtual void AddLights(Transform root)
        {
            float lx = HX * 0.48f;
            float ly = FY + Ceil - 0.45f;
            AddLight(root, "Light_A", new Vector3(-lx, ly, 0.3f), 8.5f, LightIntensity, LightColor);
            AddLight(root, "Light_B", new Vector3(lx, ly, -0.3f), 8.5f, LightIntensity, LightColor);
        }

        protected static void AddLight(Transform root, string name, Vector3 pos, float rangeM, float intensity, Color c)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c;
            l.intensity = intensity;
            l.range = rangeM * StarshipCommandPostMesh.WorldPerMeter;
            l.shadows = LightShadows.None;
        }

        public void Build(InteriorMeshBuilder b)
        {
            // Foundation slab and interior deck floor.
            b.Box(M.DarkSteel, new Vector3(0f, FY * 0.5f, 0f), new Vector3(HX * 2f + 0.16f, FY, HZ * 2f + 0.16f));
            b.Box(FloorMat, new Vector3(0f, FY + 0.004f, 0f), new Vector3(IX * 2f, 0.008f, IZ * 2f));
            // Recessed floor expansion seams (subtle industrial grid).
            b.Box(M.DarkSteel, new Vector3(0f, FY + 0.009f, 0f), new Vector3(IX * 2f - 0.2f, 0.003f, 0.03f));
            b.Box(M.DarkSteel, new Vector3(0f, FY + 0.009f, 0f), new Vector3(0.03f, 0.003f, IZ * 2f - 0.2f));

            // Far (+z), left (-x), and right (+x) composite walls.
            BuildWall(b, new Vector3(0f, 0f, HZ - Thick * 0.5f), new Vector3(HX * 2f, 1f, Thick), alongX: true, span: HX * 2f);
            BuildWall(b, new Vector3(-HX + Thick * 0.5f, 0f, 0f), new Vector3(Thick, 1f, HZ * 2f), alongX: false, span: HZ * 2f);
            BuildWall(b, new Vector3(HX - Thick * 0.5f, 0f, 0f), new Vector3(Thick, 1f, HZ * 2f), alongX: false, span: HZ * 2f);

            // Structural vertical wall ribs.
            float ribH = Ceil - 0.16f;
            float ribY = FY + 0.08f + ribH * 0.5f;
            foreach (float x in new[] { -IX * 0.65f, IX * 0.65f })
                b.Box(M.Rib, new Vector3(x, ribY, IZ - 0.045f), new Vector3(0.11f, ribH, 0.09f));
            foreach (float z in new[] { -IZ * 0.55f, 0f, IZ * 0.55f })
            {
                b.Box(M.Rib, new Vector3(-IX + 0.045f, ribY, z), new Vector3(0.09f, ribH, 0.11f));
                b.Box(M.Rib, new Vector3(IX - 0.045f, ribY, z), new Vector3(0.09f, ribH, 0.11f));
            }

            // Corner structural pilasters.
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    b.Box(M.DarkSteel, new Vector3(sx * (IX - 0.07f), FY + Ceil * 0.5f, sz * (IZ - 0.07f)), new Vector3(0.16f, Ceil, 0.16f));

            // Pressurized airlock door on the far wall.
            AddAirlock(b, AirlockX, IZ - 0.02f);

            // Building-specific machinery, consoles, tanks, and work zones.
            BuildProps(b);
        }

        /// <summary>Closes the near (-z) wall and full ceiling with structural beams and LED light strips (NO cutaways).</summary>
        public void BuildClosure(InteriorMeshBuilder b)
        {
            // Near (-z) solid wall.
            BuildWall(b, new Vector3(0f, 0f, -HZ + Thick * 0.5f), new Vector3(HX * 2f, 1f, Thick), alongX: true, span: HX * 2f);
            float ribH = Ceil - 0.16f;
            float ribY = FY + 0.08f + ribH * 0.5f;
            foreach (float x in new[] { -IX * 0.65f, 0f, IX * 0.65f })
                b.Box(M.Rib, new Vector3(x, ribY, -IZ + 0.045f), new Vector3(0.11f, ribH, 0.09f));

            // Interior status plaque & bulkhead viewport strip on near wall.
            b.Box(M.DarkSteel, new Vector3(-IX * 0.35f, FY + 1.55f, -IZ + 0.03f), new Vector3(0.55f, 0.38f, 0.04f));
            b.Box(M.Screen, new Vector3(-IX * 0.35f, FY + 1.55f, -IZ + 0.055f), new Vector3(0.46f, 0.28f, 0.015f));
            b.Box(M.Steel, new Vector3(IX * 0.35f, FY + 1.45f, -IZ + 0.04f), new Vector3(0.44f, 0.62f, 0.06f));
            b.Box(M.Green, new Vector3(IX * 0.35f - 0.12f, FY + 1.66f, -IZ + 0.075f), new Vector3(0.06f, 0.04f, 0.015f));
            b.Box(M.Amber, new Vector3(IX * 0.35f + 0.02f, FY + 1.66f, -IZ + 0.075f), new Vector3(0.06f, 0.04f, 0.015f));

            // Solid roof slab and interior ceiling paneling.
            float top = FY + Ceil;
            b.Box(M.Shell, new Vector3(0f, top + 0.07f, 0f), new Vector3(HX * 2f + 0.12f, 0.14f, HZ * 2f + 0.12f));
            b.Box(M.Panel, new Vector3(0f, top - 0.008f, 0f), new Vector3(IX * 2f, 0.016f, IZ * 2f));

            // Overhead ceiling cross-trusses.
            foreach (float z in new[] { -IZ * 0.55f, 0f, IZ * 0.55f })
                b.Box(M.Rib, new Vector3(0f, top - 0.06f, z), new Vector3(IX * 2f, 0.10f, 0.12f));

            // Dual longitudinal overhead LED light troffers.
            float lx = IX * 0.48f;
            float len = IZ * 2f - 0.8f;
            foreach (float x in new[] { -lx, lx })
            {
                b.Box(M.DarkSteel, new Vector3(x, top - 0.055f, 0f), new Vector3(0.34f, 0.09f, len));
                b.Box(M.Strip, new Vector3(x, top - 0.105f, 0f), new Vector3(0.22f, 0.016f, len - 0.14f));
            }
        }

        protected abstract void BuildProps(InteriorMeshBuilder b);

        void BuildWall(InteriorMeshBuilder b, Vector3 c, Vector3 size, bool alongX, float span)
        {
            float yc = FY + Ceil * 0.5f;
            b.Box(M.Shell, new Vector3(c.x, yc, c.z), new Vector3(size.x, Ceil, size.z));
            float inset = Thick * 0.5f + 0.007f;
            Vector3 p = new Vector3(
                alongX ? c.x : c.x + (c.x < 0f ? inset : -inset),
                0f,
                alongX ? c.z + (c.z < 0f ? inset : -inset) : c.z);
            Vector3 s(float along, float h) => alongX ? new Vector3(along, h, 0.014f) : new Vector3(0.014f, h, along);
            float innerSpan = span - Thick * 2f;
            b.Box(WallMat, new Vector3(p.x, yc, p.z), s(innerSpan, Ceil));
            b.Box(AccentMat, new Vector3(p.x, FY + 0.13f, p.z), s(innerSpan, 0.26f));
            b.Box(AccentMat, new Vector3(p.x, FY + 1.08f, p.z), s(innerSpan, 0.065f));
            b.Box(M.DarkSteel, new Vector3(p.x, FY + Ceil - 0.07f, p.z), s(innerSpan, 0.12f));
        }

        protected void AddAirlock(InteriorMeshBuilder b, float x, float z)
        {
            float hw = 0.56f;
            b.Box(M.Navy, new Vector3(x - hw, FY + 1.12f, z), new Vector3(0.11f, 2.24f, 0.07f));
            b.Box(M.Navy, new Vector3(x + hw, FY + 1.12f, z), new Vector3(0.11f, 2.24f, 0.07f));
            b.Box(M.Navy, new Vector3(x, FY + 2.27f, z), new Vector3(1.24f, 0.13f, 0.07f));
            b.Box(M.Steel, new Vector3(x, FY + 1.09f, z + 0.01f), new Vector3(1.0f, 2.16f, 0.05f));
            b.Box(M.DarkSteel, new Vector3(x, FY + 1.09f, z - 0.015f), new Vector3(0.04f, 2.08f, 0.02f));
            b.Box(M.Glass, new Vector3(x - 0.22f, FY + 1.62f, z - 0.018f), new Vector3(0.24f, 0.34f, 0.02f));
            b.Box(M.Glass, new Vector3(x + 0.22f, FY + 1.62f, z - 0.018f), new Vector3(0.24f, 0.34f, 0.02f));
            b.Box(M.Hazard, new Vector3(x, FY + 0.14f, z - 0.018f), new Vector3(0.98f, 0.14f, 0.02f));
            b.Box(M.Green, new Vector3(x, FY + 2.45f, z - 0.02f), new Vector3(0.28f, 0.09f, 0.05f));
            b.Box(M.DarkSteel, new Vector3(x + 0.82f, FY + 1.32f, z - 0.01f), new Vector3(0.22f, 0.30f, 0.04f));
            b.Box(M.Screen, new Vector3(x + 0.82f, FY + 1.35f, z - 0.032f), new Vector3(0.16f, 0.18f, 0.015f));
            AddHazardStrip(b, x, z - 0.55f, 1.2f, 0.42f, 6);
        }

        protected void AddHazardStrip(InteriorMeshBuilder b, float cx, float cz, float w, float d, int stripes)
        {
            float sw = w / stripes;
            for (int k = 0; k < stripes; k++)
            {
                float sx = cx - w * 0.5f + sw * (k + 0.5f);
                b.Box(k % 2 == 0 ? M.Hazard : M.Navy, new Vector3(sx, FY + 0.008f, cz), new Vector3(sw, 0.009f, d));
            }
        }

        /// <summary>Hard-sci-fi telemetry console facing along yawDeg (0 = facing -z, 180 = facing +z, 90 = facing -x, -90 = facing +x).</summary>
        protected void AddConsole(InteriorMeshBuilder b, Vector3 floorPos, float yawDeg, float width = 1.4f, int screenMat = M.Screen)
        {
            Quaternion q = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 P(float lx, float ly, float lz) => floorPos + q * new Vector3(lx, ly, lz);

            // Base pedestals and modesty panel.
            b.Box(M.DarkSteel, P(-width * 0.42f, 0.38f, 0f), new Vector3(0.10f, 0.76f, 0.62f), yawDeg);
            b.Box(M.DarkSteel, P(width * 0.42f, 0.38f, 0f), new Vector3(0.10f, 0.76f, 0.62f), yawDeg);
            b.Box(M.Navy, P(0f, 0.38f, 0.22f), new Vector3(width - 0.16f, 0.68f, 0.06f), yawDeg);
            // Desk top.
            b.Box(M.Steel, P(0f, 0.78f, 0f), new Vector3(width, 0.06f, 0.70f), yawDeg);
            // Keyboard / control deck.
            b.Box(M.DarkSteel, P(0f, 0.825f, -0.14f), new Vector3(width * 0.68f, 0.03f, 0.22f), yawDeg);
            b.Box(M.Green, P(-width * 0.28f, 0.842f, -0.14f), new Vector3(0.06f, 0.01f, 0.04f), yawDeg);
            b.Box(M.Amber, P(-width * 0.18f, 0.842f, -0.14f), new Vector3(0.06f, 0.01f, 0.04f), yawDeg);
            // Monitor riser and dual screens.
            b.Box(M.DarkSteel, P(0f, 0.96f, 0.20f), new Vector3(width * 0.88f, 0.30f, 0.16f), yawDeg);
            float sw = (width * 0.80f - 0.08f) * 0.5f;
            b.Box(screenMat, P(-sw * 0.5f - 0.03f, 1.18f, 0.15f), new Vector3(sw, 0.34f, 0.04f), yawDeg);
            b.Box(screenMat, P(sw * 0.5f + 0.03f, 1.18f, 0.15f), new Vector3(sw, 0.34f, 0.04f), yawDeg);
            b.Box(M.DarkSteel, P(0f, 1.18f, 0.185f), new Vector3(width * 0.86f, 0.38f, 0.03f), yawDeg);
        }

        protected void AddStool(InteriorMeshBuilder b, Vector3 floorPos, int cushionMat = M.Cushion)
        {
            b.Disc(M.DarkSteel, floorPos + Vector3.up * 0.03f, 0.22f, 10, true);
            b.Cyl(M.DarkSteel, floorPos, 0.22f, 0f, 0.03f, 0f, 360f, 10, true);
            b.Cyl(M.Steel, floorPos, 0.045f, 0.03f, 0.44f, 0f, 360f, 8, true);
            b.Cyl(cushionMat, floorPos, 0.19f, 0.44f, 0.50f, 0f, 360f, 12, true);
            b.Disc(cushionMat, floorPos + Vector3.up * 0.50f, 0.19f, 12, true);
        }

        protected void AddVerticalTank(InteriorMeshBuilder b, Vector3 floorPos, float r, float h, int bodyMat, int bandMat, int glowMat = -1)
        {
            // Mounting pedestal ring.
            b.Cyl(M.DarkSteel, floorPos, r * 1.06f, 0f, 0.18f, 0f, 360f, 14, true);
            b.Disc(M.DarkSteel, floorPos + Vector3.up * 0.18f, r * 1.06f, 14, true);
            // Main pressure vessel.
            b.Cyl(bodyMat, floorPos, r, 0.18f, h - 0.18f, 0f, 360f, 16, true);
            b.Disc(bodyMat, floorPos + Vector3.up * (h - 0.18f), r, 16, true);
            // Top dome cap & valve neck.
            b.Cyl(M.Steel, floorPos, r * 0.65f, h - 0.18f, h - 0.05f, 0f, 360f, 12, true);
            b.Disc(M.Steel, floorPos + Vector3.up * (h - 0.05f), r * 0.65f, 12, true);
            b.Cyl(M.DarkSteel, floorPos, r * 0.22f, h - 0.05f, h + 0.14f, 0f, 360f, 8, true);
            // Structural collar bands.
            b.Cyl(bandMat, floorPos, r + 0.025f, h * 0.30f, h * 0.36f, 0f, 360f, 16, true);
            b.Cyl(bandMat, floorPos, r + 0.025f, h * 0.68f, h * 0.74f, 0f, 360f, 16, true);
            // Optional glowing sight-gauge strip or level ring.
            if (glowMat >= 0)
            {
                b.Box(M.DarkSteel, floorPos + new Vector3(0f, h * 0.50f, -r - 0.02f), new Vector3(0.14f, h * 0.42f, 0.05f));
                b.Box(glowMat, floorPos + new Vector3(0f, h * 0.50f, -r - 0.045f), new Vector3(0.08f, h * 0.36f, 0.02f));
            }
        }

        protected void AddHorizontalTank(InteriorMeshBuilder b, Vector3 centerPos, float length, float r, bool alongX, int bodyMat, int bandMat)
        {
            // Cradles down to FY.
            float legH = Mathf.Max(0.15f, centerPos.y - FY - r * 0.75f);
            float legY = FY + legH * 0.5f;
            float off = length * 0.32f;
            if (alongX)
            {
                b.Box(M.DarkSteel, new Vector3(centerPos.x - off, legY, centerPos.z), new Vector3(0.14f, legH, r * 1.6f));
                b.Box(M.DarkSteel, new Vector3(centerPos.x + off, legY, centerPos.z), new Vector3(0.14f, legH, r * 1.6f));
                b.Box(bodyMat, centerPos, new Vector3(length, r * 1.75f, r * 1.75f));
                b.Box(bodyMat, centerPos, new Vector3(length - 0.08f, r * 1.95f, r * 1.25f));
                b.Box(bodyMat, centerPos, new Vector3(length - 0.08f, r * 1.25f, r * 1.95f));
                b.Box(bandMat, new Vector3(centerPos.x - off, centerPos.y, centerPos.z), new Vector3(0.09f, r * 2.02f, r * 2.02f));
                b.Box(bandMat, new Vector3(centerPos.x + off, centerPos.y, centerPos.z), new Vector3(0.09f, r * 2.02f, r * 2.02f));
                b.Box(M.Steel, new Vector3(centerPos.x - length * 0.5f - 0.06f, centerPos.y, centerPos.z), new Vector3(0.12f, r * 1.3f, r * 1.3f));
                b.Box(M.Steel, new Vector3(centerPos.x + length * 0.5f + 0.06f, centerPos.y, centerPos.z), new Vector3(0.12f, r * 1.3f, r * 1.3f));
            }
            else
            {
                b.Box(M.DarkSteel, new Vector3(centerPos.x, legY, centerPos.z - off), new Vector3(r * 1.6f, legH, 0.14f));
                b.Box(M.DarkSteel, new Vector3(centerPos.x, legY, centerPos.z + off), new Vector3(r * 1.6f, legH, 0.14f));
                b.Box(bodyMat, centerPos, new Vector3(r * 1.75f, r * 1.75f, length));
                b.Box(bodyMat, centerPos, new Vector3(r * 1.25f, r * 1.95f, length - 0.08f));
                b.Box(bodyMat, centerPos, new Vector3(r * 1.95f, r * 1.25f, length - 0.08f));
                b.Box(bandMat, new Vector3(centerPos.x, centerPos.y, centerPos.z - off), new Vector3(r * 2.02f, r * 2.02f, 0.09f));
                b.Box(bandMat, new Vector3(centerPos.x, centerPos.y, centerPos.z + off), new Vector3(r * 2.02f, r * 2.02f, 0.09f));
                b.Box(M.Steel, new Vector3(centerPos.x, centerPos.y, centerPos.z - length * 0.5f - 0.06f), new Vector3(r * 1.3f, r * 1.3f, 0.12f));
                b.Box(M.Steel, new Vector3(centerPos.x, centerPos.y, centerPos.z + length * 0.5f + 0.06f), new Vector3(r * 1.3f, r * 1.3f, 0.12f));
            }
        }

        protected void AddServerRack(InteriorMeshBuilder b, Vector3 floorPos, float yawDeg, float w = 0.78f, float h = 2.05f, float d = 0.55f)
        {
            Quaternion q = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 P(float lx, float ly, float lz) => floorPos + q * new Vector3(lx, ly, lz);

            b.Box(M.DarkSteel, P(0f, h * 0.5f, 0f), new Vector3(w, h, d), yawDeg);
            b.Box(M.Navy, P(0f, h * 0.5f, -d * 0.5f - 0.01f), new Vector3(w - 0.08f, h - 0.12f, 0.02f), yawDeg);
            for (int k = 0; k < 5; k++)
            {
                float y = 0.34f + k * 0.34f;
                b.Box(M.Steel, P(0f, y, -d * 0.5f - 0.022f), new Vector3(w - 0.14f, 0.22f, 0.02f), yawDeg);
                b.Box(k % 2 == 0 ? M.Green : M.CyanGlow, P(-w * 0.28f, y + 0.04f, -d * 0.5f - 0.036f), new Vector3(0.08f, 0.03f, 0.015f), yawDeg);
                b.Box(M.Amber, P(w * 0.24f, y + 0.04f, -d * 0.5f - 0.036f), new Vector3(0.06f, 0.03f, 0.015f), yawDeg);
            }
        }

        protected void AddShelfUnit(InteriorMeshBuilder b, Vector3 floorPos, float yawDeg, float w = 1.3f, float h = 1.9f, float d = 0.48f, int crateMat = M.Navy)
        {
            Quaternion q = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 P(float lx, float ly, float lz) => floorPos + q * new Vector3(lx, ly, lz);

            foreach (float sx in new[] { -w * 0.46f, w * 0.46f })
                foreach (float sz in new[] { -d * 0.44f, d * 0.44f })
                    b.Box(M.DarkSteel, P(sx, h * 0.5f, sz), new Vector3(0.05f, h, 0.05f), yawDeg);

            for (int s = 0; s < 4; s++)
            {
                float sy = 0.18f + s * 0.52f;
                b.Box(M.Steel, P(0f, sy, 0f), new Vector3(w, 0.04f, d), yawDeg);
                if (s < 3)
                {
                    b.Box(crateMat, P(-w * 0.24f, sy + 0.17f, 0f), new Vector3(w * 0.36f, 0.28f, d * 0.72f), yawDeg);
                    b.Box(M.White, P(w * 0.22f, sy + 0.15f, 0f), new Vector3(w * 0.32f, 0.24f, d * 0.68f), yawDeg);
                }
            }
        }
    }
}
