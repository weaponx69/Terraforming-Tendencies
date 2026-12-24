using System.Collections.Generic;
using GameDevTV.RTS.Units;
using UnityEngine;
using M = GameDevTV.RTS.MainGame.InteriorMats;
using B = GameDevTV.RTS.MainGame.InteriorMeshBuilder;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-168 building 2: the Urban Green Commons cutaway. Sizes follow the Blender inflatable (tt-inflatables-staging,
    /// commons()): a steel ring r 1.5-4.55 m (0.3 m high), a ring tube (major 3.0 m, minor 1.35 m, squashed to 1.215 m tall,
    /// top 2.73 m), a glass hub r 1.75 m with a cap to 3.7 m, a two-course regolith berm at r 4.6 m and the airlock. Inside: a
    /// tiled garden atrium under the hub (raised tree planter, four curved navy-and-amber benches, a ring of shrub planters with
    /// warm grow lamps) and the ring hall round it (coffee bar with stools, lounge sofa facing the rec screen, four cafe tables,
    /// perimeter planters, airlock with hazard landing). The near half of the tube and the near skylight are cut away.
    /// Visual only: Commons seats, morale and day-off rules are unchanged. Interior metres, +z = far side.
    /// </summary>
    public sealed class CommonsInteriorLayout : IBuildingInteriorLayout, IEnclosedInteriorLayout
    {
        public string BuildingName => "Urban Green Commons";
        public string DisplayName => "Urban Green Commons";
        public string MenuName => "Commons";
        public string Hint => "Garden atrium, lounge, cafe and coffee bar. Crew on their Commons day off relax here in their indoor jumpsuits.";
        public InteriorCrew Crew => InteriorCrew.CommonsDayOff;
        public float FloorY => FY;
        public float ViewRadius => 4.9f;

        public Vector3 ClampWalk(Vector3 localPos)
        {
            float maxR = FloorR - 0.35f;
            const float minR = 1.15f; // clear of the central raised tree planter (r 0.9 m)
            float rSq = localPos.x * localPos.x + localPos.z * localPos.z;
            if (rSq > maxR * maxR)
            {
                float k = maxR / Mathf.Sqrt(rSq);
                localPos.x *= k;
                localPos.z *= k;
            }
            else if (rSq < minR * minR)
            {
                if (rSq < 1e-6f) { localPos.x = minR; localPos.z = 0f; }
                else
                {
                    float k = minR / Mathf.Sqrt(rSq);
                    localPos.x *= k;
                    localPos.z *= k;
                }
            }
            localPos.y = FY;
            return localPos;
        }

        public const float Rm = 3.0f, Rt = 1.35f, Rv = 1.215f, Yc = 1.515f, T = 0.08f, BaseY = 0.3f, FY = 0.6f;
        public const float CutA0 = -14.48f, CutA1 = 194.48f, AirlockDeg = 180f;
        public const float HubR = 1.75f, HoopY = 2.75f, CrownY = 3.7f;
        public const float PlantR0 = 1.72f, PlantR1 = 2.12f, PlantH = 0.5f;
        static readonly float PhOut = Mathf.Asin((FY - Yc) / Rv) * Mathf.Rad2Deg;
        static readonly float PhIn = Mathf.Asin((FY - Yc) / (Rv - T)) * Mathf.Rad2Deg;
        static readonly float FloorR = Rm + (Rt - T) * Mathf.Cos(PhIn * Mathf.Deg2Rad);
        static readonly float OuterFloorR = Rm + Rt * Mathf.Cos(PhOut * Mathf.Deg2Rad);

        static readonly float[] BenchDeg = { 45f, 135f, 225f, 315f };
        static readonly float[] RingGapDeg = { 0f, 90f, 180f, 270f };
        static readonly float[] BarStoolDeg = { 132f, 145f, 158f };
        const float BenchR = 1.43f, BenchTop = 0.44f, SofaR = 2.5f, SofaTop = 0.42f, BarStoolR = 2.8f, BarStoolTop = 0.72f;
        const float ChairTop = 0.46f, TableTop = 0.74f, TableR = 0.35f;
        const float CounterA0 = 126f, CounterA1 = 164f;

        static readonly List<InteriorSpot> spots = new List<InteriorSpot>();
        static readonly List<int> sitOrder = new List<int>(), standOrder = new List<int>();
        static readonly List<(Vector3 c, bool round)> tables = new List<(Vector3, bool)>();
        static readonly List<(Vector3 p, Vector3 f, bool chair)> seats = new List<(Vector3, Vector3, bool)>();

        static CommonsInteriorLayout()
        {
            // Sitting places (indices 0..22).
            var bench = new int[8];
            for (int i = 0; i < 4; i++)
                for (int k = 0; k < 2; k++)
                {
                    float deg = BenchDeg[i] + (k == 0 ? -11f : 11f);
                    bench[i * 2 + k] = Add(new InteriorSpot(SeatPose.Sit, "Atrium bench", B.Polar(deg, BenchR, 0f, FY), BenchTop,
                        -B.Radial(deg), 0f, -0.3f, -1.0f));
                }
            var sofa = new int[3];
            for (int k = 0; k < 3; k++)
            {
                float deg = 77f + 13f * k;
                sofa[k] = Add(new InteriorSpot(SeatPose.Sit, "Lounge sofa", B.Polar(deg, SofaR, 0f, FY), SofaTop, B.Radial(deg), 0f, -0.35f, -1.1f));
            }
            var bar = new int[3];
            for (int k = 0; k < 3; k++)
            {
                float deg = BarStoolDeg[k];
                bar[k] = Add(new InteriorSpot(SeatPose.Sit, "Coffee bar stool", B.Polar(deg, BarStoolR, 0f, FY), BarStoolTop, B.Radial(deg), 0f, -0.5f, -1.25f));
            }
            // Cafe tables: two chairs each at 35 and 0 degrees, round stools at 300 (three) and 240 (two).
            var cafe = new List<int>();
            void Table(float deg, float r, float[] dirs, bool chairs)
            {
                Vector3 c = B.Polar(deg, r, 0f, FY);
                tables.Add((c, true));
                foreach (float dd in dirs)
                {
                    Vector3 p = c + B.Radial(dd) * 0.62f;
                    Vector3 f = (c - p); f.y = 0f; f.Normalize();
                    seats.Add((p, f, chairs));
                    cafe.Add(Add(new InteriorSpot(SeatPose.Sit, chairs ? "Cafe chair" : "Cafe stool", p, ChairTop, f, 0f, -0.45f, -1.2f)));
                }
            }
            Table(35f, 2.95f, new[] { 35f + 90f, 35f - 90f }, true);
            Table(0f, 2.95f, new[] { 90f, -90f }, true);
            Table(300f, 2.85f, new[] { 30f, 150f, 270f }, false);
            Table(240f, 2.85f, new[] { 240f + 90f, 240f - 90f }, false);

            // Standing places (indices 23..30).
            var stand = new List<int>();
            void Stand(float deg, float r, Vector3 face) => stand.Add(Add(new InteriorSpot(SeatPose.None, "Floor", B.Polar(deg, r, 0f, FY), 0f, face.normalized)));
            Stand(90f, 1.2f, -B.Radial(90f));
            Stand(0f, 1.2f, -B.Radial(0f));
            Stand(270f, 1.2f, -B.Radial(270f));
            Stand(170f, 2.75f, B.Polar(150f, 3.2f, 0f, 0f) - B.Polar(170f, 2.75f, 0f, 0f));
            Stand(200f, 2.9f, B.Polar(215f, 2.9f, 0f, 0f) - B.Polar(200f, 2.9f, 0f, 0f));
            Stand(215f, 2.9f, B.Polar(200f, 2.9f, 0f, 0f) - B.Polar(215f, 2.9f, 0f, 0f));
            Stand(330f, 2.5f, -B.Radial(330f));
            Stand(4f, 2.25f, B.Radial(0f));

            // Fill order spreads the crew round the room.
            sitOrder.AddRange(new[] { bench[0], sofa[1], cafe[0], bar[1], cafe[4], bench[2], cafe[2], bench[6], sofa[0], cafe[7],
                bar[0], bench[4], cafe[1], cafe[5], sofa[2], cafe[3], bench[1], bar[2], cafe[8], cafe[6], bench[3], bench[7], bench[5] });
            standOrder.AddRange(new[] { stand[3], stand[0], stand[4], stand[5], stand[7], stand[6], stand[1], stand[2] });
        }

        static int Add(InteriorSpot s) { spots.Add(s); return spots.Count - 1; }

        public int SpotCount => spots.Count;
        public InteriorSpot Spot(int i) => spots[Mathf.Clamp(i, 0, spots.Count - 1)];

        public IEnumerable<int> SpotOrder(bool wantsBed, bool clockRunning)
        {
            // No beds here. While the clock runs: a standing place after every three seats; paused: standing places only.
            if (!clockRunning) { foreach (int i in standOrder) yield return i; yield break; }
            int s = 0;
            for (int i = 0; i < sitOrder.Count; i++)
            {
                yield return sitOrder[i];
                if (i % 3 == 2 && s < standOrder.Count) yield return standOrder[s++];
            }
            while (s < standOrder.Count) yield return standOrder[s++];
        }

        public void AddLights(Transform root)
        {
            Light(root, "Light_Atrium", new Vector3(0f, FY + 2.3f, 0.3f), 6.5f, 2.0f, new Color(1f, 0.86f, 0.66f));
            Light(root, "Light_GrowLamps", new Vector3(0f, FY + 1.3f, 1.9f), 3.5f, 0.9f, new Color(1f, 0.64f, 0.48f));
            Light(root, "Light_Lounge", B.Polar(90f, 2.9f, 0f, FY + 1.9f), 4f, 1.2f, new Color(1f, 0.84f, 0.66f));
            Light(root, "Light_Bar", B.Polar(145f, 2.9f, 0f, FY + 1.8f), 4f, 1.3f, new Color(1f, 0.78f, 0.5f));
            Light(root, "Light_Cafe", B.Polar(285f, 2.6f, 0f, FY + 2.0f), 4.5f, 1.0f, new Color(1f, 0.86f, 0.7f));
        }

        static void Light(Transform root, string name, Vector3 pos, float rangeM, float intensity, Color c)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c;
            l.range = rangeM * StarshipCommandPostMesh.WorldPerMeter;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
        }

        // ── geometry ──

        public void Build(B b)
        {
            BuildBase(b);
            BuildShell(b);
            BuildFloor(b);
            BuildAirlock(b);
            BuildAtrium(b);
            BuildSkylight(b);
            BuildBar(b);
            BuildLounge(b);
            BuildCafe(b);
            BuildPerimeterPlanters(b);
        }

        static Vector3 TP(float th, float ph, float sh)
        {
            float a = ph * Mathf.Deg2Rad;
            return B.Radial(th) * (Rm + (Rt - sh) * Mathf.Cos(a)) + Vector3.up * (Yc + (Rv - sh) * Mathf.Sin(a));
        }

        static Vector3 TN(float th, float ph)
        {
            float a = ph * Mathf.Deg2Rad;
            var n = new Vector2(Mathf.Cos(a) / Rt, Mathf.Sin(a) / Rv).normalized;
            return B.Radial(th) * n.x + Vector3.up * n.y;
        }

        /// <summary>Patch of the ring tube (sh = inward offset); inward = faces the inside of the tube.</summary>
        static void Tube(B b, int m, float th0, float th1, float ph0, float ph1, int nth, int nph, float sh, bool inward)
        {
            float sg = inward ? -1f : 1f;
            for (int i = 0; i < nth; i++)
            {
                float t0 = Mathf.Lerp(th0, th1, i / (float)nth), t1 = Mathf.Lerp(th0, th1, (i + 1) / (float)nth);
                for (int j = 0; j < nph; j++)
                {
                    float p0 = Mathf.Lerp(ph0, ph1, j / (float)nph), p1 = Mathf.Lerp(ph0, ph1, (j + 1) / (float)nph);
                    b.Quad(m, TP(t0, p0, sh), TP(t1, p0, sh), TP(t1, p1, sh), TP(t0, p1, sh),
                        TN(t0, p0) * sg, TN(t1, p0) * sg, TN(t1, p1) * sg, TN(t0, p1) * sg, TN((t0 + t1) * 0.5f, (p0 + p1) * 0.5f) * sg);
                }
            }
        }

        static bool NearAirlock(float deg, float half) => Mathf.Abs(Mathf.DeltaAngle(deg, AirlockDeg)) < half;

        void BuildBase(B b)
        {
            b.Cyl(M.Steel, Vector3.zero, 4.55f, 0f, BaseY, 0f, 360f, 64, true);
            b.Annulus(M.Steel, new Vector3(0f, BaseY, 0f), Rm, 4.55f, 0f, 360f, 64, true);
            const int bags = 48;
            for (int course = 0; course < 2; course++)
                for (int k = 0; k < bags; k++)
                {
                    float deg = (k + (course == 1 ? 0.5f : 0f)) * 360f / bags;
                    if (NearAirlock(deg, 13f)) continue;
                    b.BoxRadial(M.Regolith, deg, 4.62f - course * 0.06f, 0f, 0.15f + course * 0.28f, 0.32f, 0.28f, 0.58f);
                }
        }

        void BuildShell(B b)
        {
            // Low skirt of the tube all round (below the floor line), then the far half of the tube to its crown.
            Tube(b, M.Shell, 0f, 360f, -90f, PhOut, 72, 3, 0f, false);
            Tube(b, M.Shell, CutA0, CutA1, PhOut, 90f, 44, 16, 0f, false);
            Tube(b, M.Panel, CutA0, CutA1, PhIn, 90f, 44, 16, T, true);
            // Inner trims: navy skirting, warm cove strip, navy rail.
            Tube(b, M.Navy, CutA0, CutA1, PhIn, PhIn + 8f, 44, 1, T + 0.01f, true);
            Tube(b, M.Strip, CutA0, CutA1, 24f, 28.5f, 44, 1, T + 0.012f, true);
            Tube(b, M.Navy, CutA0, CutA1, 52f, 55f, 44, 1, T + 0.01f, true);
            // Steel bands: 16 round the outside (as the model), ribs inside the far half (not across the airlock).
            for (int k = 0; k < 16; k++)
            {
                float th = k * 22.5f;
                bool kept = Mathf.DeltaAngle(CutA0, th) >= 0f && Mathf.DeltaAngle(th, CutA1) >= 0f;
                Tube(b, M.Rib, th - 0.8f, th + 0.8f, -90f, kept ? 90f : PhOut, 1, kept ? 18 : 3, -0.012f, false);
                if (kept && !NearAirlock(th, 14f)) Tube(b, M.Rib, th - 0.8f, th + 0.8f, PhIn, 90f, 1, 16, T + 0.02f, true);
            }
            // Cut ends and crown edge (navy, both sides).
            foreach (float th in new[] { CutA0, CutA1 })
            {
                Vector3 n = th == CutA0 ? -B.Tangent(th) : B.Tangent(th);
                for (int j = 0; j < 16; j++)
                {
                    float p0 = Mathf.Lerp(PhIn, 90f, j / 16f), p1 = Mathf.Lerp(PhIn, 90f, (j + 1) / 16f);
                    b.Quad(M.Navy, TP(th, p0, 0f), TP(th, p1, 0f), TP(th, p1, T), TP(th, p0, T), n);
                    b.Quad(M.Navy, TP(th, p0, 0f), TP(th, p1, 0f), TP(th, p1, T), TP(th, p0, T), -n);
                }
            }
            for (int i = 0; i < 44; i++)
            {
                float t0 = Mathf.Lerp(CutA0, CutA1, i / 44f), t1 = Mathf.Lerp(CutA0, CutA1, (i + 1) / 44f);
                Vector3 n = -B.Radial((t0 + t1) * 0.5f);
                b.Quad(M.Navy, TP(t0, 90f, 0f), TP(t1, 90f, 0f), TP(t1, 90f, T), TP(t0, 90f, T), n);
                b.Quad(M.Navy, TP(t0, 90f, 0f), TP(t1, 90f, 0f), TP(t1, 90f, T), TP(t0, 90f, T), -n);
            }
            // Floor rim between the floor and the outer skin.
            b.Annulus(M.Navy, new Vector3(0f, FY, 0f), FloorR - 0.01f, OuterFloorR, 0f, 360f, 72, true);
        }

        /// <summary>
        /// HGW-183: the near half of the ring tube, the ring-hall ceiling between the tube crown and the hub, and the near half of the
        /// skylight frame, so first-person ride-along stands in a closed Commons. The hub stays the glass skylight (frame only).
        /// </summary>
        public void BuildClosure(B b)
        {
            float c0 = CutA1, c1 = CutA0 + 360f;
            Tube(b, M.Shell, c0, c1, PhOut, 90f, 32, 16, 0f, false);
            Tube(b, M.Panel, c0, c1, PhIn, 90f, 32, 16, T, true);
            Tube(b, M.Navy, c0, c1, PhIn, PhIn + 8f, 32, 1, T + 0.01f, true);
            Tube(b, M.Strip, c0, c1, 24f, 28.5f, 32, 1, T + 0.012f, true);
            Tube(b, M.Navy, c0, c1, 52f, 55f, 32, 1, T + 0.01f, true);
            // Ring-hall ceiling from the tube crown in to the skylight hoop (all round).
            b.Annulus(M.Shell, new Vector3(0f, Yc + Rv, 0f), HubR, Rm, 0f, 360f, 72, true);
            b.Annulus(M.Panel, new Vector3(0f, Yc + Rv - T, 0f), HubR, Rm, 0f, 360f, 72, false);
            b.Cyl(M.Navy, Vector3.zero, HubR, Yc + Rv - T, Yc + Rv, 0f, 360f, 72, false);
            // Near half of the skylight hoop and its ribs.
            b.Cyl(M.Rib, Vector3.zero, HubR + 0.03f, HoopY - 0.05f, HoopY + 0.05f, c0, c1, 32, true);
            b.Cyl(M.Rib, Vector3.zero, HubR - 0.03f, HoopY - 0.05f, HoopY + 0.05f, c0, c1, 32, false);
            b.Annulus(M.Rib, new Vector3(0f, HoopY + 0.05f, 0f), HubR - 0.03f, HubR + 0.03f, c0, c1, 32, true);
            b.Annulus(M.Rib, new Vector3(0f, HoopY - 0.05f, 0f), HubR - 0.03f, HubR + 0.03f, c0, c1, 32, false);
            foreach (float th in new[] { 195f, 225f, 255f, 285f, 315f, 345f })
            {
                Vector3 prev = B.Polar(th, HubR, 0f, HoopY);
                for (int k = 1; k <= 10; k++)
                {
                    float t = k * 9f * Mathf.Deg2Rad;
                    Vector3 p = B.Radial(th) * (HubR * Mathf.Cos(t)) + Vector3.up * (HoopY + (CrownY - HoopY) * Mathf.Sin(t));
                    b.Beam(M.Rib, prev, p, 0.05f);
                    prev = p;
                }
            }
        }

        void BuildFloor(B b)
        {
            Vector3 f = new Vector3(0f, FY, 0f);
            b.Disc(M.Tile, f, 1.62f, 48, true);
            b.Annulus(M.Amber, f + Vector3.up * 0.003f, 1.62f, 1.68f, 0f, 360f, 64, true);
            b.Annulus(M.Floor, f, 1.68f, FloorR - 0.2f, 0f, 360f, 72, true);
            b.Annulus(M.Navy, f, FloorR - 0.2f, FloorR, 0f, 360f, 72, true);
            b.Annulus(M.Rib, f + Vector3.up * 0.003f, 2.86f, 2.88f, 0f, 360f, 72, true);
            for (int k = 0; k < 12; k++) b.BoxRadial(M.Rib, k * 30f + 15f, 2.85f, 0f, FY + 0.002f, 1.3f, 0.004f, 0.02f);
            b.Annulus(M.Rib, f + Vector3.up * 0.003f, 1.2f, 1.22f, 0f, 360f, 48, true);
            for (int k = 0; k < 8; k++) b.BoxRadial(M.Rib, k * 45f + 22.5f, 1.3f, 0f, FY + 0.002f, 0.7f, 0.004f, 0.02f);
        }

        void BuildAirlock(B b)
        {
            float a = AirlockDeg;
            // Vestibule outside the tube (the model's airlock), door frame and door inside, hazard landing on the floor.
            b.BoxRadial(M.Shell, a, 4.6f, 0f, BaseY + 0.95f, 1.7f, 1.9f, 1.3f);
            b.BoxRadial(M.Navy, a, 4.6f, 0f, BaseY + 1.93f, 1.74f, 0.08f, 1.34f);
            b.BoxRadial(M.Navy, a, 5.46f, 0f, BaseY + 0.95f, 0.04f, 1.6f, 0.9f);
            for (int s = -1; s <= 1; s += 2) b.BoxRadial(M.Navy, a, 3.55f, s * 0.55f, FY + 0.93f, 0.18f, 1.86f, 0.12f);
            b.BoxRadial(M.Navy, a, 3.55f, 0f, FY + 1.8f, 0.18f, 0.12f, 1.22f);
            b.BoxRadial(M.Steel, a, 3.6f, 0f, FY + 0.88f, 0.05f, 1.74f, 0.98f);
            b.BoxRadial(M.Glass, a, 3.57f, 0f, FY + 1.38f, 0.02f, 0.32f, 0.36f);
            b.BoxRadial(M.Green, a, 3.5f, 0.72f, FY + 1.45f, 0.05f, 0.1f, 0.1f);
            b.BoxRadial(M.Hazard, a, 3.2f, 0f, FY + 0.004f, 0.5f, 0.008f, 1.1f);
            for (int k = 0; k < 5; k++) b.BoxRadial(M.Navy, a, 3.2f, -0.44f + k * 0.22f, FY + 0.006f, 0.5f, 0.008f, 0.07f);
        }

        void BuildAtrium(B b)
        {
            // Central raised tree planter.
            b.Cyl(M.Navy, Vector3.zero, 0.9f, FY, FY + 0.45f, 0f, 360f, 32, true);
            b.Annulus(M.Amber, new Vector3(0f, FY + 0.45f, 0f), 0.8f, 0.9f, 0f, 360f, 32, true);
            b.Cyl(M.Navy, Vector3.zero, 0.8f, FY + 0.38f, FY + 0.45f, 0f, 360f, 32, false);
            b.Disc(M.Plant, new Vector3(0f, FY + 0.4f, 0f), 0.8f, 32, true);
            b.Cyl(M.Grow, Vector3.zero, 0.905f, FY + 0.36f, FY + 0.41f, 0f, 360f, 32, true);
            // Tree: trunk, three branches, a layered canopy.
            b.Cyl(M.Bark, Vector3.zero, 0.09f, FY + 0.4f, FY + 1.95f, 0f, 360f, 10, true);
            b.Beam(M.Bark, new Vector3(0f, FY + 1.5f, 0f), new Vector3(0.35f, FY + 2.15f, 0.12f), 0.07f);
            b.Beam(M.Bark, new Vector3(0f, FY + 1.6f, 0f), new Vector3(-0.32f, FY + 2.1f, -0.18f), 0.07f);
            b.Beam(M.Bark, new Vector3(0f, FY + 1.7f, 0f), new Vector3(-0.05f, FY + 2.3f, 0.3f), 0.06f);
            b.Blob(M.Leaf, new Vector3(0f, FY + 2.25f, 0f), new Vector3(0.85f, 0.5f, 0.85f), 11, 7);
            b.Blob(M.Leaf2, new Vector3(0.28f, FY + 2.6f, 0.1f), new Vector3(0.52f, 0.38f, 0.52f), 9, 6);
            b.Blob(M.Leaf2, new Vector3(-0.3f, FY + 2.5f, -0.2f), new Vector3(0.5f, 0.36f, 0.5f), 9, 6);
            b.Blob(M.Leaf, new Vector3(-0.05f, FY + 2.82f, 0.08f), new Vector3(0.36f, 0.28f, 0.36f), 9, 6);
            for (int k = 0; k < 6; k++)
            {
                float deg = k * 60f + 15f;
                float s = 0.15f + 0.04f * (k % 3);
                b.Blob(k % 2 == 0 ? M.Leaf2 : M.Leaf, B.Polar(deg, 0.56f, 0f, FY + 0.43f + s * 0.6f), new Vector3(s, s * 0.85f, s), 7, 5);
                if (k % 2 == 1) b.Blob(M.Amber, B.Polar(deg + 12f, 0.6f, 0f, FY + 0.48f), new Vector3(0.05f, 0.05f, 0.05f), 5, 4);
            }
            // Four curved benches facing the tree.
            foreach (float c in BenchDeg) BuildBench(b, c - 24f, c + 24f);
            // Shrub planter ring with gaps on the four walkways, warm grow lamps over the far half.
            for (int g = 0; g < 4; g++)
            {
                float a0 = RingGapDeg[g] + 13f, a1 = RingGapDeg[(g + 1) % 4] + (g == 3 ? 360f : 0f) - 13f;
                bool far = g < 2;
                BuildPlanterArc(b, PlantR0, PlantR1, a0, a1, PlantH, far ? 1f : 0.7f, 12);
                if (far)
                {
                    float mid = (a0 + a1) * 0.5f;
                    foreach (float la in new[] { mid - 16f, mid + 16f })
                    {
                        b.Box(M.Steel, B.Polar(la, PlantR1 - 0.03f, 0f, FY + 1.03f), new Vector3(0.04f, 1.06f, 0.04f));
                        b.Beam(M.Steel, B.Polar(la, PlantR1 - 0.03f, 0f, FY + 1.55f), B.Polar(la, 1.95f, 0f, FY + 1.55f), 0.035f);
                        b.BoxRadial(M.Navy, la, 1.92f, 0f, FY + 1.56f, 0.16f, 0.05f, 0.62f);
                        b.BoxRadial(M.Grow, la, 1.92f, 0f, FY + 1.525f, 0.12f, 0.02f, 0.56f);
                    }
                }
            }
        }

        static void BuildBench(B b, float a0, float a1)
        {
            float r0 = 1.25f, r1 = 1.62f, y = FY + BenchTop;
            b.Annulus(M.Amber, new Vector3(0f, y, 0f), r0, r1, a0, a1, 10, true);
            b.Cyl(M.Navy, Vector3.zero, r0, FY + 0.06f, y, a0, a1, 10, false);
            b.Cyl(M.Navy, Vector3.zero, r0 + 0.04f, FY, FY + 0.06f, a0, a1, 10, false);
            b.Cyl(M.Navy, Vector3.zero, r1 + 0.06f, FY, FY + 0.88f, a0, a1, 10, true);
            b.Cyl(M.Navy, Vector3.zero, r1, y, FY + 0.88f, a0, a1, 10, false);
            b.Annulus(M.Navy, new Vector3(0f, FY + 0.88f, 0f), r1 - 0.01f, r1 + 0.07f, a0, a1, 10, true);
            b.Cyl(M.Amber, Vector3.zero, r1 - 0.012f, y + 0.08f, FY + 0.8f, a0 + 1.5f, a1 - 1.5f, 10, false);
            foreach (float e in new[] { a0, a1 })
                b.BoxRadial(M.Navy, e, (r0 + r1 + 0.06f) * 0.5f, 0f, FY + 0.3f, r1 + 0.06f - r0, 0.6f, 0.05f);
        }

        static void BuildPlanterArc(B b, float r0, float r1, float a0, float a1, float h, float shrub, int segs)
        {
            b.Cyl(M.Navy, Vector3.zero, r1, FY, FY + h, a0, a1, segs, true);
            b.Cyl(M.Navy, Vector3.zero, r0, FY, FY + h, a0, a1, segs, false);
            b.Annulus(M.Amber, new Vector3(0f, FY + h, 0f), r0, r0 + 0.06f, a0, a1, segs, true);
            b.Annulus(M.Amber, new Vector3(0f, FY + h, 0f), r1 - 0.06f, r1, a0, a1, segs, true);
            b.Annulus(M.Plant, new Vector3(0f, FY + h - 0.04f, 0f), r0 + 0.06f, r1 - 0.06f, a0, a1, segs, true);
            b.Cyl(M.Grow, Vector3.zero, r1 + 0.004f, FY + h - 0.12f, FY + h - 0.07f, a0, a1, segs, true);
            foreach (float e in new[] { a0, a1 })
                b.BoxRadial(M.Navy, e, (r0 + r1) * 0.5f, 0f, FY + h * 0.5f, r1 - r0, h, 0.04f);
            float mr = (r0 + r1) * 0.5f, len = (a1 - a0) * Mathf.Deg2Rad * mr;
            int n = Mathf.Max(2, Mathf.RoundToInt(len / 0.32f));
            for (int i = 0; i < n; i++)
            {
                float deg = Mathf.Lerp(a0, a1, (i + 0.5f) / n);
                float s = (0.13f + 0.05f * ((i * 7) % 3)) * shrub;
                float rr = mr + ((i % 2 == 0) ? -0.05f : 0.05f);
                b.Blob(i % 3 == 0 ? M.Leaf : M.Leaf2, B.Polar(deg, rr, 0f, FY + h + s * 0.45f), new Vector3(s, s * (0.8f + 0.25f * (i % 2)), s), 7, 5);
                if (i % 4 == 1) b.Blob(M.Amber, B.Polar(deg + 3f, rr + 0.06f, 0f, FY + h + s * 0.9f), new Vector3(0.045f, 0.045f, 0.045f), 5, 4);
            }
        }

        void BuildSkylight(B b)
        {
            // Hub skylight frame (the glass itself is left out so the garden stays visible): posts, a hoop over the far half,
            // and meridian ribs up to the crown.
            float[] ribs = { 15f, 45f, 75f, 105f, 135f, 165f };
            foreach (float th in ribs)
            {
                b.Box(M.Rib, B.Polar(th, HubR, 0f, (FY + HoopY) * 0.5f), new Vector3(0.06f, HoopY - FY, 0.06f), -th);
                Vector3 prev = B.Polar(th, HubR, 0f, HoopY);
                for (int k = 1; k <= 10; k++)
                {
                    float t = k * 9f * Mathf.Deg2Rad;
                    Vector3 p = B.Radial(th) * (HubR * Mathf.Cos(t)) + Vector3.up * (HoopY + (CrownY - HoopY) * Mathf.Sin(t));
                    b.Beam(M.Rib, prev, p, 0.05f);
                    prev = p;
                }
            }
            b.Cyl(M.Rib, Vector3.zero, HubR + 0.03f, HoopY - 0.05f, HoopY + 0.05f, CutA0, CutA1, 40, true);
            b.Cyl(M.Rib, Vector3.zero, HubR - 0.03f, HoopY - 0.05f, HoopY + 0.05f, CutA0, CutA1, 40, false);
            b.Annulus(M.Rib, new Vector3(0f, HoopY + 0.05f, 0f), HubR - 0.03f, HubR + 0.03f, CutA0, CutA1, 40, true);
            b.Annulus(M.Rib, new Vector3(0f, HoopY - 0.05f, 0f), HubR - 0.03f, HubR + 0.03f, CutA0, CutA1, 40, false);
            b.Cyl(M.Steel, new Vector3(0f, 0f, 0f), 0.14f, CrownY - 0.06f, CrownY + 0.02f, 0f, 360f, 12, true);
            b.Disc(M.Steel, new Vector3(0f, CrownY - 0.06f, 0f), 0.14f, 12, false);
        }

        void BuildBar(B b)
        {
            float a0 = CounterA0, a1 = CounterA1;
            b.Cyl(M.Navy, Vector3.zero, 3.3f, FY, FY + 0.96f, a0, a1, 12, false);
            b.Cyl(M.Amber, Vector3.zero, 3.295f, FY + 0.82f, FY + 0.87f, a0, a1, 12, false);
            b.Cyl(M.Strip, Vector3.zero, 3.295f, FY + 0.06f, FY + 0.09f, a0, a1, 12, false);
            b.Annulus(M.White, new Vector3(0f, FY + 1.0f, 0f), 3.06f, 3.7f, a0 - 1f, a1 + 1f, 12, true);
            b.Annulus(M.White, new Vector3(0f, FY + 0.96f, 0f), 3.06f, 3.7f, a0 - 1f, a1 + 1f, 12, false);
            b.Cyl(M.White, Vector3.zero, 3.06f, FY + 0.96f, FY + 1.0f, a0 - 1f, a1 + 1f, 12, false);
            foreach (float e in new[] { a0, a1 }) b.BoxRadial(M.Navy, e, 3.5f, 0f, FY + 0.48f, 0.4f, 0.96f, 0.04f);
            // Coffee machine, cups, a pastry case, a little menu screen.
            b.BoxRadial(M.Steel, 140f, 3.5f, 0f, FY + 1.22f, 0.32f, 0.44f, 0.36f);
            b.BoxRadial(M.Navy, 140f, 3.5f, 0f, FY + 1.46f, 0.34f, 0.04f, 0.38f);
            b.BoxRadial(M.Screen, 140f, 3.335f, 0.08f, FY + 1.3f, 0.01f, 0.1f, 0.12f);
            b.BoxRadial(M.Navy, 140f, 3.37f, -0.06f, FY + 1.08f, 0.1f, 0.06f, 0.12f);
            foreach (float cd in new[] { 131f, 148f, 152f, 159f })
            {
                Vector3 c = B.Polar(cd, 3.28f, 0f, 0f);
                b.Cyl(M.White, c, 0.04f, FY + 1.0f, FY + 1.09f, 0f, 360f, 8, true);
                b.Disc(M.Bark, c + Vector3.up * (FY + 1.085f), 0.035f, 8, true);
            }
            b.BoxRadial(M.Glass, 156f, 3.5f, 0f, FY + 1.11f, 0.3f, 0.22f, 0.42f);
            b.BoxRadial(M.Amber, 156f, 3.5f, 0f, FY + 1.03f, 0.26f, 0.03f, 0.36f);
            b.BoxRadial(M.Navy, 133f, 3.55f, 0f, FY + 1.06f, 0.06f, 0.12f, 0.08f);
            b.BoxRadial(M.Screen, 133f, 3.52f, 0f, FY + 1.3f, 0.03f, 0.36f, 0.5f);
            // Bar stools.
            foreach (float d in BarStoolDeg) BuildStool(b, B.Polar(d, BarStoolR, 0f, 0f), BarStoolTop, true);
        }

        static void BuildStool(B b, Vector3 c, float top, bool footRing)
        {
            c.y = 0f;
            b.Disc(M.Steel, c + Vector3.up * (FY + 0.015f), 0.18f, 12, true);
            b.Cyl(M.Steel, c, 0.18f, FY, FY + 0.015f, 0f, 360f, 12, true);
            b.Cyl(M.Steel, c, 0.03f, FY, FY + top - 0.05f, 0f, 360f, 8, true);
            if (footRing) b.Annulus(M.Steel, c + Vector3.up * (FY + 0.28f), 0.13f, 0.16f, 0f, 360f, 12, true);
            b.Cyl(M.Navy, c, 0.17f, FY + top - 0.06f, FY + top - 0.02f, 0f, 360f, 14, true);
            b.Cyl(M.Amber, c, 0.17f, FY + top - 0.02f, FY + top, 0f, 360f, 14, true);
            b.Disc(M.Amber, c + Vector3.up * (FY + top), 0.17f, 14, true);
        }

        void BuildLounge(B b)
        {
            // Rec screen on a navy media console against the far wall, and a curved sofa facing it.
            b.BoxRadial(M.Navy, 90f, 3.42f, 0f, FY + 0.28f, 0.44f, 0.56f, 1.9f);
            b.BoxRadial(M.Amber, 90f, 3.195f, 0f, FY + 0.5f, 0.01f, 0.04f, 1.86f);
            b.BoxRadial(M.Navy, 90f, 3.5f, 0f, FY + 0.62f, 0.12f, 0.12f, 0.3f);
            b.BoxRadial(M.Navy, 90f, 3.5f, 0f, FY + 1.13f, 0.07f, 0.98f, 1.74f);
            b.BoxRadial(M.Screen, 90f, 3.463f, 0f, FY + 1.13f, 0.01f, 0.86f, 1.6f);
            for (int s = -1; s <= 1; s += 2) b.BoxRadial(M.Steel, 90f, 3.4f, s * 0.78f, FY + 0.74f, 0.18f, 0.36f, 0.16f);
            float a0 = 70f, a1 = 110f, r0 = 2.24f, r1 = 2.74f, y = FY + SofaTop;
            b.Annulus(M.Amber, new Vector3(0f, y, 0f), r0 + 0.08f, r1, a0, a1, 10, true);
            b.Cyl(M.Navy, Vector3.zero, r1, FY + 0.05f, y, a0, a1, 10, true);
            b.Cyl(M.Navy, Vector3.zero, r1 - 0.04f, FY, FY + 0.05f, a0, a1, 10, true);
            b.Cyl(M.Navy, Vector3.zero, r0, FY, FY + 0.88f, a0, a1, 10, false);
            b.Cyl(M.Navy, Vector3.zero, r0 + 0.08f, y, FY + 0.88f, a0, a1, 10, true);
            b.Annulus(M.Navy, new Vector3(0f, FY + 0.88f, 0f), r0 - 0.01f, r0 + 0.09f, a0, a1, 10, true);
            b.Cyl(M.Amber, Vector3.zero, r0 + 0.092f, y + 0.08f, FY + 0.8f, a0 + 1.5f, a1 - 1.5f, 10, true);
            foreach (float e in new[] { a0, a1 })
                b.BoxRadial(M.Navy, e, (r0 + r1) * 0.5f, 0f, FY + 0.31f, r1 - r0, 0.62f, 0.07f);
            // Low coffee table between sofa and screen? No: the walk to the screen stays clear. A rug instead.
            b.Annulus(M.Bedding, new Vector3(0f, FY + 0.004f, 0f), 2.76f, 3.15f, 74f, 106f, 8, true);
        }

        void BuildCafe(B b)
        {
            foreach (var t in tables)
            {
                Vector3 c = t.c; c.y = 0f;
                b.Disc(M.Steel, c + Vector3.up * (FY + 0.015f), 0.22f, 14, true);
                b.Cyl(M.Steel, c, 0.22f, FY, FY + 0.015f, 0f, 360f, 14, true);
                b.Cyl(M.Steel, c, 0.04f, FY, FY + TableTop - 0.03f, 0f, 360f, 8, true);
                b.Disc(M.White, c + Vector3.up * (FY + TableTop), TableR, 20, true);
                b.Disc(M.White, c + Vector3.up * (FY + TableTop - 0.03f), TableR, 20, false);
                b.Cyl(M.Navy, c, TableR, FY + TableTop - 0.03f, FY + TableTop, 0f, 360f, 20, true);
                b.Cyl(M.White, c + B.Radial(30f) * 0.12f, 0.035f, FY + TableTop, FY + TableTop + 0.08f, 0f, 360f, 8, true);
            }
            foreach (var s in seats)
            {
                if (!s.chair) { BuildStool(b, s.p, ChairTop, false); continue; }
                float yaw = Mathf.Atan2(s.f.x, s.f.z) * Mathf.Rad2Deg;
                Vector3 p = s.p; p.y = 0f;
                Quaternion q = Quaternion.Euler(0f, yaw, 0f);
                b.Box(M.Amber, p + Vector3.up * (FY + ChairTop - 0.03f), new Vector3(0.42f, 0.06f, 0.42f), yaw);
                b.Box(M.Navy, p + Vector3.up * (FY + ChairTop - 0.075f), new Vector3(0.44f, 0.03f, 0.44f), yaw);
                for (int i = 0; i < 4; i++)
                {
                    Vector3 o = q * new Vector3((i % 2 == 0 ? -1f : 1f) * 0.18f, 0f, (i < 2 ? -1f : 1f) * 0.18f);
                    b.Box(M.Steel, p + o + Vector3.up * (FY + (ChairTop - 0.09f) * 0.5f), new Vector3(0.03f, ChairTop - 0.09f, 0.03f), yaw);
                }
                b.Box(M.Navy, p - s.f * 0.2f + Vector3.up * (FY + ChairTop + 0.22f), new Vector3(0.42f, 0.4f, 0.04f), yaw);
                b.Box(M.Amber, p - s.f * 0.18f + Vector3.up * (FY + ChairTop + 0.24f), new Vector3(0.36f, 0.26f, 0.01f), yaw);
            }
        }

        void BuildPerimeterPlanters(B b)
        {
            BuildPlanterArc(b, 3.22f, 3.68f, 48f, 66f, 0.55f, 1.5f, 6);
            BuildPlanterArc(b, 3.22f, 3.68f, 111f, 124f, 0.55f, 1.5f, 5);
            BuildPlanterArc(b, 3.22f, 3.62f, 262f, 285f, 0.32f, 0.9f, 7);
            // A small tree in the wide far planter.
            Vector3 c = B.Polar(57f, 3.45f, 0f, 0f);
            b.Cyl(M.Bark, c, 0.05f, FY + 0.5f, FY + 1.35f, 0f, 360f, 8, true);
            b.Blob(M.Leaf, c + Vector3.up * (FY + 1.5f), new Vector3(0.34f, 0.3f, 0.34f), 9, 6);
            b.Blob(M.Leaf2, c + Vector3.up * (FY + 1.75f) + B.Radial(147f) * 0.05f, new Vector3(0.22f, 0.2f, 0.22f), 7, 5);
        }
    }
}

