using System.Collections.Generic;
using GameDevTV.RTS.Units;
using UnityEngine;
using M = GameDevTV.RTS.MainGame.InteriorMats;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Enclosed 3D hard-sci-fi interior for the Outpost Inflatable Command Center (and Sector Command Center / Spaceport).
    /// Domed pressurized command hub (4.2 m radius, ribbed ceiling to 4.9 m): central holographic Mars operations table,
    /// curved 3-station telemetry &amp; comms console with swivel stools, reserve battery &amp; power-distribution rack,
    /// supply/hydroponics wall bay, 2 emergency crew fold-down bunks, and pressurized airlock. NO cutaways.
    /// </summary>
    public sealed class CommandCenterInteriorLayout : IBuildingInteriorLayout, IEnclosedInteriorLayout
    {
        public string BuildingName => "Command Center";
        public string DisplayName => "Command Center";
        public string MenuName => "Command Center";
        public InteriorCrew Crew => InteriorCrew.Residents;
        public string Hint => "Outpost Command Center: ops table, comms consoles, reserve battery bank and emergency berths.";
        public float FloorY => FY;
        public float ViewRadius => R + 0.6f;

        public const float R = 4.2f, Thick = 0.12f, FY = 0.48f, WallTop = 3.55f, CapRise = 1.35f;

        public Vector3 ClampWalk(Vector3 localPos)
        {
            float maxR = R - Thick - 0.42f;
            float rSq = localPos.x * localPos.x + localPos.z * localPos.z;
            if (rSq > maxR * maxR)
            {
                float k = maxR / Mathf.Sqrt(rSq);
                localPos.x *= k;
                localPos.z *= k;
            }
            localPos.y = FY;
            return localPos;
        }

        static readonly InteriorSpot[] AllSpots =
        {
            // 3 seated telemetry console stations facing the curved front-far ops console.
            new InteriorSpot(SeatPose.Sit, "Comms console", new Vector3(-1.35f, FY, 1.85f), 0.48f, new Vector3(-0.35f, 0f, 0.94f), 0f, -0.45f, -1.15f),
            new InteriorSpot(SeatPose.Sit, "Ops console",   new Vector3(0.00f,  FY, 2.08f), 0.48f, Vector3.forward,                0f, -0.45f, -1.15f),
            new InteriorSpot(SeatPose.Sit, "Power console", new Vector3(1.35f,  FY, 1.85f), 0.48f, new Vector3(0.35f,  0f, 0.94f), 0f, -0.45f, -1.15f),
            // 2 emergency fold-down crew bunks on the right (+x) bay.
            new InteriorSpot(SeatPose.Lie, "Emergency berth A", new Vector3(2.85f, FY, -0.20f), 0.50f, Vector3.forward, 0.65f),
            new InteriorSpot(SeatPose.Lie, "Emergency berth B", new Vector3(2.85f, FY, -0.20f), 1.56f, Vector3.forward, 0.65f),
            // Standing spots around the central holo-ops table & battery wall.
            new InteriorSpot(SeatPose.None, "Holo-table", new Vector3(-1.15f, FY, -0.25f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "Holo-table", new Vector3(1.15f,  FY, -0.25f), 0f, Vector3.left),
            new InteriorSpot(SeatPose.None, "Battery bay", new Vector3(-2.35f, FY, 0.40f), 0f, Vector3.left),
            new InteriorSpot(SeatPose.None, "Airlock deck", new Vector3(0.00f, FY, -2.05f), 0f, Vector3.forward),
        };

        public int SpotCount => AllSpots.Length;
        public InteriorSpot Spot(int i) => AllSpots[Mathf.Clamp(i, 0, AllSpots.Length - 1)];

        public IEnumerable<int> SpotOrder(bool wantsBed, bool clockRunning)
        {
            if (wantsBed)
            {
                yield return 3; yield return 4;
            }
            if (clockRunning)
            {
                yield return 1; yield return 0; yield return 2;
            }
            yield return 5; yield return 6; yield return 7; yield return 8;
            if (!wantsBed)
            {
                yield return 3; yield return 4;
            }
        }

        public void AddLights(Transform root)
        {
            Light(root, "CmdLight_Center", new Vector3(0f, FY + 3.1f, 0f), 10f, 2.2f, new Color(0.92f, 0.96f, 1f));
            Light(root, "CmdLight_Ops",    new Vector3(0f, FY + 2.2f, 1.8f), 6.5f, 1.4f, new Color(0.55f, 0.85f, 1f));
            Light(root, "CmdLight_Bunks",  new Vector3(2.4f, FY + 2.3f, -0.4f), 6f, 1.2f, new Color(1f, 0.88f, 0.72f));
        }

        static void Light(Transform root, string lname, Vector3 pos, float rangeM, float intensity, Color c)
        {
            var go = new GameObject(lname);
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
            float ir = R - Thick;
            // Raised steel foundation ring & circular slate floor with navy inner ring.
            b.Cyl(M.DarkSteel, Vector3.zero, R + 0.12f, 0f, FY, 0f, 360f, 32, true);
            b.Disc(M.Floor, Vector3.up * FY, ir, 32, true);
            b.Annulus(M.Navy, Vector3.up * (FY + 0.008f), ir - 0.35f, ir, 0f, 360f, 32, true);
            b.Annulus(M.CyanGlow, Vector3.up * (FY + 0.01f), 1.35f, 1.42f, 0f, 360f, 28, true);

            // Far half wall (0..180 deg) + eave; BuildClosure completes the full 360 dome.
            BuildWallArc(b, 0f, 180f, 20);

            // Central holographic Mars sector operations table.
            b.Cyl(M.DarkSteel, Vector3.up * FY, 0.42f, 0f, 0.78f, 0f, 360f, 14, true);
            b.Cyl(M.Navy, Vector3.up * FY, 0.92f, 0.78f, 0.90f, 0f, 360f, 20, true);
            b.Disc(M.Navy, Vector3.up * (FY + 0.90f), 0.92f, 20, true);
            b.Disc(M.CyanGlow, Vector3.up * (FY + 0.912f), 0.76f, 20, true);
            // Tiny holographic terrain contour markers on the map table.
            b.Box(M.White, new Vector3(-0.22f, FY + 0.95f, 0.14f), new Vector3(0.18f, 0.06f, 0.14f));
            b.Box(M.Amber, new Vector3(0.24f, FY + 0.96f, -0.10f), new Vector3(0.12f, 0.08f, 0.12f));
            b.Box(M.Green, new Vector3(0.02f, FY + 0.95f, -0.26f), new Vector3(0.14f, 0.05f, 0.10f));

            // Curved 3-station comms & telemetry command console along the far (+z) arc.
            float[] stationDeg = { 62f, 90f, 118f };
            for (int i = 0; i < stationDeg.Length; i++)
            {
                float deg = stationDeg[i];
                b.BoxRadial(M.DarkSteel, deg, 3.10f, 0f, FY + 0.39f, 0.70f, 0.78f, 1.32f);
                b.BoxRadial(M.Steel,     deg, 3.05f, 0f, FY + 0.80f, 0.78f, 0.06f, 1.36f);
                b.BoxRadial(M.DarkSteel, deg, 3.30f, 0f, FY + 1.18f, 0.08f, 0.44f, 1.24f);
                b.BoxRadial(i == 1 ? M.CyanGlow : M.Screen, deg, 3.24f, 0f, FY + 1.18f, 0.03f, 0.36f, 1.12f);
                b.BoxRadial(M.Green,     deg, 2.86f, -0.35f, FY + 0.84f, 0.06f, 0.02f, 0.12f);
                b.BoxRadial(M.Amber,     deg, 2.86f,  0.35f, FY + 0.84f, 0.06f, 0.02f, 0.12f);
            }
            // Swivel stools for the 3 command stations.
            foreach (var sp in new[] { AllSpots[0].Pos, AllSpots[1].Pos, AllSpots[2].Pos })
            {
                b.Cyl(M.DarkSteel, sp, 0.22f, 0f, 0.04f, 0f, 360f, 10, true);
                b.Cyl(M.Steel, sp, 0.045f, 0.04f, 0.44f, 0f, 360f, 8, true);
                b.Cyl(M.Cushion, sp, 0.19f, 0.44f, 0.50f, 0f, 360f, 12, true);
                b.Disc(M.Cushion, sp + Vector3.up * 0.50f, 0.19f, 12, true);
            }

            // Left (-x) wall: Reserve Battery & Power Distribution Bank + Comms Server Rack.
            for (int k = 0; k < 3; k++)
            {
                float z = -0.95f + k * 0.92f;
                b.Box(M.DarkSteel, new Vector3(-3.35f, FY + 1.05f, z), new Vector3(0.62f, 2.10f, 0.78f));
                b.Box(M.Navy,      new Vector3(-3.03f, FY + 1.05f, z), new Vector3(0.03f, 1.92f, 0.68f));
                b.Box(M.Amber,     new Vector3(-3.00f, FY + 1.72f, z), new Vector3(0.02f, 0.10f, 0.54f));
                b.Box(M.Green,     new Vector3(-3.00f, FY + 1.48f, z - 0.16f), new Vector3(0.02f, 0.07f, 0.18f));
                b.Box(M.CyanGlow,  new Vector3(-3.00f, FY + 1.48f, z + 0.16f), new Vector3(0.02f, 0.07f, 0.18f));
                b.Box(M.Copper,    new Vector3(-3.20f, FY + 2.22f, z), new Vector3(0.16f, 0.24f, 0.16f));
            }
            // Heavy overhead copper/steel power busbar from battery bank up into the ceiling.
            b.Beam(M.Copper, new Vector3(-3.20f, FY + 2.34f, -1.1f), new Vector3(-3.20f, FY + 2.34f, 1.1f), 0.10f);

            // Right (+x) wall: 2-tier emergency crew bunks & supply lockers.
            // 2026-12-20 (Brian t1397u/t1398u): the solid block around the bedding buried the colonist lying there, and the
            // 0.84 m mattress was too thin for a bunk. Open 2-tier bunk frame, mattresses 1.40 m wide, centred on the
            // lying spots (x 2.85), open on the room side so the sleeper shows.
            const float bx = 2.85f, bw = 1.40f, bl = 2.00f, bz = -0.20f;
            float xIn = bx - bw * 0.5f, xOut = bx + bw * 0.5f;
            foreach (float px in new[] { xIn + 0.04f, xOut - 0.04f })
                foreach (float pz in new[] { bz - bl * 0.5f + 0.04f, bz + bl * 0.5f - 0.04f })
                    b.Box(M.DarkSteel, new Vector3(px, FY + 1.02f, pz), new Vector3(0.08f, 2.04f, 0.08f));
            // Back panel against the wall side only.
            b.Box(M.DarkSteel, new Vector3(xOut - 0.02f, FY + 1.02f, bz), new Vector3(0.04f, 2.04f, bl));
            // Bed platforms under each mattress.
            b.Box(M.Steel, new Vector3(bx, FY + 0.33f, bz), new Vector3(bw, 0.08f, bl));
            b.Box(M.Steel, new Vector3(bx, FY + 1.39f, bz), new Vector3(bw, 0.08f, bl));
            // Low side rail on the room side of the lower bunk, below the sleeper.
            b.Box(M.Steel, new Vector3(xIn + 0.02f, FY + 0.30f, bz), new Vector3(0.04f, 0.14f, bl));
            b.Box(M.Bedding,   new Vector3(bx, FY + 0.44f, bz), new Vector3(bw - 0.06f, 0.14f, 1.92f));
            b.Box(M.White,     new Vector3(bx, FY + 0.54f,  0.54f), new Vector3(bw - 0.30f, 0.10f, 0.34f));
            b.Box(M.Bedding,   new Vector3(bx, FY + 1.50f, bz), new Vector3(bw - 0.06f, 0.14f, 1.92f));
            b.Box(M.White,     new Vector3(bx, FY + 1.60f,  0.54f), new Vector3(bw - 0.30f, 0.10f, 0.34f));
            b.Box(M.Strip,     new Vector3(xOut - 0.05f, FY + 0.92f, bz), new Vector3(0.03f, 0.05f, 1.20f));
            b.Box(M.Strip,     new Vector3(xOut - 0.05f, FY + 1.94f, bz), new Vector3(0.03f, 0.05f, 1.20f));

            // Compact hydroponic / emergency ration rack beside the bunks.
            b.Box(M.Steel, new Vector3(2.85f, FY + 1.05f, 1.45f), new Vector3(0.56f, 2.10f, 0.85f));
            b.Box(M.Plant, new Vector3(2.68f, FY + 0.76f, 1.45f), new Vector3(0.32f, 0.22f, 0.68f));
            b.Box(M.Plant, new Vector3(2.68f, FY + 1.38f, 1.45f), new Vector3(0.32f, 0.22f, 0.68f));
            b.Box(M.Grow,  new Vector3(2.68f, FY + 1.08f, 1.45f), new Vector3(0.10f, 0.03f, 0.68f));
            b.Box(M.Grow,  new Vector3(2.68f, FY + 1.70f, 1.45f), new Vector3(0.10f, 0.03f, 0.68f));
        }

        /// <summary>Completes the near (-z) curved wall, pressurized airlock, and full ribbed dome roof (NO cutaways).</summary>
        public void BuildClosure(InteriorMeshBuilder b)
        {
            BuildWallArc(b, 180f, 360f, 20);
            BuildDomeCap(b, 28, 7);

            // Pressurized airlock door on the near (-z, 270 deg) wall.
            float az = -(R - Thick - 0.05f);
            b.Box(M.Navy,      new Vector3(-0.56f, FY + 1.12f, az), new Vector3(0.11f, 2.24f, 0.08f));
            b.Box(M.Navy,      new Vector3( 0.56f, FY + 1.12f, az), new Vector3(0.11f, 2.24f, 0.08f));
            b.Box(M.Navy,      new Vector3( 0.00f, FY + 2.27f, az), new Vector3(1.24f, 0.13f, 0.08f));
            b.Box(M.Steel,     new Vector3( 0.00f, FY + 1.09f, az - 0.01f), new Vector3(1.00f, 2.16f, 0.05f));
            b.Box(M.Glass,     new Vector3( 0.00f, FY + 1.62f, az + 0.02f), new Vector3(0.34f, 0.34f, 0.02f));
            b.Box(M.Hazard,    new Vector3( 0.00f, FY + 0.14f, az + 0.02f), new Vector3(0.96f, 0.14f, 0.02f));
            b.Box(M.Green,     new Vector3( 0.00f, FY + 2.45f, az + 0.02f), new Vector3(0.28f, 0.09f, 0.05f));
            // Overhead ring light halo suspended inside the dome crown.
            b.Annulus(M.DarkSteel, Vector3.up * (WallTop + 0.15f), 1.65f, 1.95f, 0f, 360f, 24, false);
            b.Annulus(M.Strip,     Vector3.up * (WallTop + 0.12f), 1.72f, 1.88f, 0f, 360f, 24, false);
        }

        void BuildWallArc(InteriorMeshBuilder b, float a0, float a1, int segs)
        {
            float ir = R - Thick;
            b.Cyl(M.Shell, Vector3.zero, R,  FY, WallTop, a0, a1, segs, true);
            b.Cyl(M.Panel, Vector3.zero, ir, FY, WallTop, a0, a1, segs, false);
            b.Cyl(M.Navy,  Vector3.zero, ir - 0.01f, FY, FY + 0.28f, a0, a1, segs, false);
            b.Cyl(M.Navy,  Vector3.zero, ir - 0.01f, FY + 1.05f, FY + 1.12f, a0, a1, segs, false);
            b.Cyl(M.DarkSteel, Vector3.zero, ir - 0.01f, WallTop - 0.14f, WallTop, a0, a1, segs, false);
            // Structural ribs every 30 degrees.
            for (float d = a0; d < a1; d += 30f)
                b.BoxRadial(M.Rib, d, ir - 0.04f, 0f, (FY + WallTop) * 0.5f, 0.09f, WallTop - FY - 0.12f, 0.10f);
        }

        void BuildDomeCap(InteriorMeshBuilder b, int segs, int rings)
        {
            float ir = R - Thick;
            for (int j = 0; j < rings; j++)
            {
                float t0 = j / (float)rings, t1 = (j + 1) / (float)rings;
                float p0 = t0 * Mathf.PI * 0.5f, p1 = t1 * Mathf.PI * 0.5f;
                float ro0 = R * Mathf.Cos(p0),  yo0 = WallTop + CapRise * Mathf.Sin(p0);
                float ro1 = R * Mathf.Cos(p1),  yo1 = WallTop + CapRise * Mathf.Sin(p1);
                float ri0 = ir * Mathf.Cos(p0), yi0 = WallTop + (CapRise - Thick) * Mathf.Sin(p0);
                float ri1 = ir * Mathf.Cos(p1), yi1 = WallTop + (CapRise - Thick) * Mathf.Sin(p1);
                for (int i = 0; i < segs; i++)
                {
                    float a0 = i * 360f / segs, a1 = (i + 1) * 360f / segs;
                    Vector3 r0 = InteriorMeshBuilder.Radial(a0), r1 = InteriorMeshBuilder.Radial(a1);
                    // Outer shell.
                    b.Quad(M.Shell, r0 * ro0 + Vector3.up * yo0, r1 * ro0 + Vector3.up * yo0,
                                    r1 * ro1 + Vector3.up * yo1, r0 * ro1 + Vector3.up * yo1,
                                    (r0 + r1 + Vector3.up).normalized);
                    // Inner dome ceiling.
                    b.Quad(M.Panel, r0 * ri0 + Vector3.up * yi0, r0 * ri1 + Vector3.up * yi1,
                                    r1 * ri1 + Vector3.up * yi1, r1 * ri0 + Vector3.up * yi0,
                                    -(r0 + r1 + Vector3.up).normalized);
                }
            }
        }
    }
}
