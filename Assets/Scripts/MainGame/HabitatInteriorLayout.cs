using System.Collections.Generic;
using GameDevTV.RTS.Units;
using UnityEngine;
using M = GameDevTV.RTS.MainGame.InteriorMats;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-168 (Brian t779u "Can we have interiors for the buildings too?"): the Modular Habitat Dome cutaway. Sizes follow
    /// the Blender inflatable (tt-inflatables-staging, habitat()): 3.4 m pillow wall on a 0.6 m steel ring, wall top 3.9 m, cap
    /// to 5.6 m. Inside: a raised slate floor with navy trim and a rug, the airlock door with a hazard-striped landing, five
    /// double-decker crew bunks (10 berths, the dome's 10 beds) set radially round the far wall with navy bedding and warm
    /// reading lights, a crew locker between each pair of bunks, storage cabinets and screens above, a round mess table with
    /// four stools, and a low galley counter on the open side. The near wall and the near roof are cut away; the far wall and
    /// the eave of the dome stay so it reads as the inside of the dome. Visual only (beds and capacity are unchanged).
    /// Interior metres, +z = far side (away from the camera).
    /// </summary>
    public sealed class HabitatInteriorLayout : IBuildingInteriorLayout, IEnclosedInteriorLayout
    {
        public string BuildingName => "Habitat";
        public string DisplayName => "Habitat";
        public string MenuName => "Habitat";
        public InteriorCrew Crew => InteriorCrew.Residents;
        public string Hint => "Crew quarters: 10 berths, lockers and the mess table. Crew at home show in their indoor jumpsuits.";
        public float FloorY => FY;
        public float ViewRadius => R + 0.6f;

        public Vector3 ClampWalk(Vector3 localPos)
        {
            float maxR = R - Thick - 0.35f;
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

        public const float R = 3.4f, Thick = 0.1f, FY = 0.62f, WallTop = 3.9f, CapRise = 1.7f;
        /// <summary>Cut: the wall runs from -14.5 to 194.5 degrees (z >= -R/4); the eave runs to 40 degrees up the cap.</summary>
        public const float CutA0 = -14.48f, CutA1 = 194.48f, EaveDeg = 40f;
        public const float AirlockDeg = 180f;
        public static readonly float[] BunkDeg = { 10f, 45f, 80f, 115f, 150f };
        public static readonly float[] LockerDeg = { -6.5f, 27.5f, 62.5f, 97.5f, 132.5f, 164.3f };
        public static readonly float[] LockerW = { 0.55f, 0.6f, 0.6f, 0.6f, 0.6f, 0.5f };
        public const float BunkR0 = 1.35f, BunkR1 = 3.25f, BunkW = 0.84f;
        public const float LowerTop = 0.47f, UpperTop = 1.57f, BunkPostH = 1.95f;
        public const float TableR = 0.55f, TableTop = 0.75f, StoolRing = 0.95f, StoolTop = 0.46f;
        public static readonly float[] StoolDeg = { 45f, 135f, 225f, 315f };
        public const float GalleyDeg = -55f;
        const float BerthMidR = 2.35f, HeadOffset = 0.7f;

        static readonly Vector3[] StandPos =
        {
            new Vector3(0.3f, 0f, -1.5f), new Vector3(-1.3f, 0f, -1.5f), new Vector3(2.27f, 0f, -0.4f),
            new Vector3(-2.3f, 0f, -0.6f), new Vector3(1.03f, 0f, -1.47f), new Vector3(-0.9f, 0f, -2.25f),
        };

        public const int Berths = 10, Stools = 4;
        public int SpotCount => Berths + Stools + StandPos.Length;

        public InteriorSpot Spot(int i)
        {
            if (i < Berths)
            {
                float deg = BunkDeg[i % 5];
                bool upper = i >= 5;
                Vector3 p = InteriorMeshBuilder.Polar(deg, BerthMidR, 0f, FY);
                return new InteriorSpot(SeatPose.Lie, upper ? "Habitat upper berth" : "Habitat lower berth", p, upper ? UpperTop : LowerTop,
                    InteriorMeshBuilder.Radial(deg), HeadOffset);
            }
            i -= Berths;
            if (i < Stools)
            {
                float deg = StoolDeg[i];
                return new InteriorSpot(SeatPose.Sit, "Mess stool", InteriorMeshBuilder.Polar(deg, StoolRing, 0f, FY), StoolTop,
                    -InteriorMeshBuilder.Radial(deg), 0f, -0.45f, -1.2f);
            }
            i -= Stools;
            Vector3 s = StandPos[Mathf.Clamp(i, 0, StandPos.Length - 1)];
            Vector3 face;
            if (i == 2) face = InteriorMeshBuilder.Radial(LockerDeg[0]);          // at their locker
            else if (i == 4) face = InteriorMeshBuilder.Radial(GalleyDeg);        // at the galley counter
            else face = new Vector3(-s.x, 0f, -s.z).normalized;                   // toward the table
            return new InteriorSpot(SeatPose.None, "Floor", new Vector3(s.x, FY, s.z), 0f, face);
        }

        public IEnumerable<int> SpotOrder(bool wantsBed, bool clockRunning)
        {
            if (wantsBed)
            {
                for (int i = 0; i < Berths; i++) yield return i;
                for (int i = 0; i < StandPos.Length; i++) yield return Berths + Stools + i;
                if (clockRunning) for (int i = 0; i < Stools; i++) yield return Berths + i;
                yield break;
            }
            if (clockRunning) for (int i = 0; i < Stools; i++) yield return Berths + i;
            for (int i = 0; i < StandPos.Length; i++) yield return Berths + Stools + i;
            for (int i = 0; i < Berths; i++) yield return i;
        }

        public void AddLights(Transform root)
        {
            Light(root, "Light_Mess", new Vector3(0f, FY + 2.6f, 0.2f), 7.5f, 2.2f, new Color(1f, 0.84f, 0.66f));
            Light(root, "Light_Bunks", new Vector3(0f, FY + 2.3f, 2.0f), 5.5f, 1.5f, new Color(1f, 0.82f, 0.62f));
            Light(root, "Light_Airlock", new Vector3(-2.4f, FY + 2.2f, 0f), 3.5f, 0.8f, new Color(0.8f, 0.9f, 1f));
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

        public void Build(InteriorMeshBuilder b)
        {
            BuildBase(b);
            BuildShell(b);
            BuildFloor(b);
            BuildAirlock(b);
            for (int i = 0; i < BunkDeg.Length; i++) BuildBunk(b, BunkDeg[i]);
            for (int i = 0; i < LockerDeg.Length; i++) BuildLocker(b, LockerDeg[i], LockerW[i], i);
            BuildMess(b);
            BuildGalley(b);
        }

        static void BuildBase(InteriorMeshBuilder b)
        {
            // Steel ring the dome stands on (full circle, low) and the regolith bag berm round it (gap at the airlock).
            b.Cyl(M.Steel, Vector3.zero, 3.75f, 0f, 0.6f, 0f, 360f, 64, true);
            b.Annulus(M.Steel, new Vector3(0f, 0.6f, 0f), R - Thick, 3.75f, 0f, 360f, 64, true);
            const int bags = 40;
            for (int course = 0; course < 2; course++)
                for (int k = 0; k < bags; k++)
                {
                    float deg = (k + (course == 1 ? 0.5f : 0f)) * 360f / bags;
                    if (Mathf.Abs(Mathf.DeltaAngle(deg, AirlockDeg)) < 22f) continue;
                    b.BoxRadial(M.Regolith, deg, 4.05f - course * 0.06f, 0f, 0.17f + course * 0.32f, 0.5f, 0.3f, 0.6f);
                }
        }

        static Vector3 Ell(float deg, float t, float off)
        {
            // Point on the cap ellipse (t = 0 at the wall top, 90 at the crown), pushed along its normal by -off (inward).
            float tr = t * Mathf.Deg2Rad;
            float r = R * Mathf.Cos(tr), y = WallTop + CapRise * Mathf.Sin(tr);
            Vector3 n = EllN(deg, t);
            return InteriorMeshBuilder.Radial(deg) * r + Vector3.up * y - n * off;
        }

        static Vector3 EllN(float deg, float t)
        {
            float tr = t * Mathf.Deg2Rad;
            Vector2 n2 = new Vector2(Mathf.Cos(tr) / R, Mathf.Sin(tr) / CapRise).normalized;
            return InteriorMeshBuilder.Radial(deg) * n2.x + Vector3.up * n2.y;
        }

        static void BuildShell(InteriorMeshBuilder b)
        {
            const int segs = 56;
            float ri = R - Thick;
            // Wall: softgoods outside, pale panels inside, from the ring top to the wall top.
            b.Cyl(M.Shell, Vector3.zero, R, 0.6f, WallTop, CutA0, CutA1, segs, true);
            b.Cyl(M.Panel, Vector3.zero, ri, FY, WallTop, CutA0, CutA1, segs, false);
            // Restraint hoops outside (as on the inflatable).
            foreach (float y in new[] { 0.6f, 1.7f, 2.8f, 3.9f })
            {
                b.Cyl(M.Steel, Vector3.zero, R + 0.04f, y - 0.045f, y + 0.045f, CutA0, CutA1, segs, true);
                b.Annulus(M.Steel, new Vector3(0f, y + 0.045f, 0f), R, R + 0.04f, CutA0, CutA1, segs, true);
            }
            // Inside: navy skirting, a navy rail, and a warm cove light strip under the eave.
            b.Cyl(M.Navy, Vector3.zero, ri - 0.01f, FY, FY + 0.14f, CutA0, CutA1, segs, false);
            b.Cyl(M.Navy, Vector3.zero, ri - 0.01f, FY + 2.92f, FY + 3.0f, CutA0, CutA1, segs, false);
            b.Cyl(M.Strip, Vector3.zero, ri - 0.012f, WallTop - 0.16f, WallTop - 0.08f, CutA0, CutA1, segs, false);
            // Eave: the cap from the wall top up to EaveDeg, both faces, ending in a navy rim.
            const int rings = 5;
            for (int j = 0; j < rings; j++)
            {
                float t0 = EaveDeg * j / rings, t1 = EaveDeg * (j + 1) / rings;
                for (int i = 0; i < segs; i++)
                {
                    float a0 = Mathf.Lerp(CutA0, CutA1, i / (float)segs), a1 = Mathf.Lerp(CutA0, CutA1, (i + 1) / (float)segs);
                    Vector3 n00 = EllN(a0, t0), n10 = EllN(a1, t0), n11 = EllN(a1, t1), n01 = EllN(a0, t1);
                    Vector3 nf = EllN((a0 + a1) * 0.5f, (t0 + t1) * 0.5f);
                    b.Quad(M.Shell, Ell(a0, t0, 0f), Ell(a1, t0, 0f), Ell(a1, t1, 0f), Ell(a0, t1, 0f), n00, n10, n11, n01, nf);
                    b.Quad(M.Panel, Ell(a0, t0, Thick), Ell(a1, t0, Thick), Ell(a1, t1, Thick), Ell(a0, t1, Thick), -n00, -n10, -n11, -n01, -nf);
                }
            }
            for (int i = 0; i < segs; i++)
            {
                float a0 = Mathf.Lerp(CutA0, CutA1, i / (float)segs), a1 = Mathf.Lerp(CutA0, CutA1, (i + 1) / (float)segs);
                Vector3 up = (Ell((a0 + a1) * 0.5f, EaveDeg + 5f, 0f) - Ell((a0 + a1) * 0.5f, EaveDeg, 0f)).normalized;
                b.Quad(M.Navy, Ell(a0, EaveDeg, 0f), Ell(a1, EaveDeg, 0f), Ell(a1, EaveDeg, Thick), Ell(a0, EaveDeg, Thick), up);
            }
            // Interior ribs up the eave (dome structure), every 30 degrees on the far side.
            for (float deg = 0f; deg <= 180.1f; deg += 30f)
            {
                for (int j = 0; j < rings; j++)
                {
                    float t0 = EaveDeg * j / rings, t1 = EaveDeg * (j + 1) / rings;
                    Vector3 tg = InteriorMeshBuilder.Tangent(deg) * 0.05f;
                    Vector3 p0 = Ell(deg, t0, Thick + 0.03f), p1 = Ell(deg, t1, Thick + 0.03f);
                    Vector3 n = -EllN(deg, (t0 + t1) * 0.5f);
                    b.Quad(M.Rib, p0 - tg, p0 + tg, p1 + tg, p1 - tg, n);
                }
                // and down the wall, behind the storage line
                Vector3 w0 = InteriorMeshBuilder.Polar(deg, R - Thick - 0.03f, 0f, FY + 3.0f);
                Vector3 w1 = InteriorMeshBuilder.Polar(deg, R - Thick - 0.03f, 0f, WallTop);
                Vector3 t = InteriorMeshBuilder.Tangent(deg) * 0.05f;
                b.Quad(M.Rib, w0 - t, w0 + t, w1 + t, w1 - t, -InteriorMeshBuilder.Radial(deg));
            }
            // Cut ends: navy caps where the wall and eave were cut.
            foreach (float a in new[] { CutA0, CutA1 })
            {
                Vector3 o = InteriorMeshBuilder.Radial(a) * R, i2 = InteriorMeshBuilder.Radial(a) * (R - Thick);
                Vector3 n = InteriorMeshBuilder.Tangent(a) * (a < 90f ? -1f : 1f);
                b.Quad(M.Navy, o + Vector3.up * 0.6f, i2 + Vector3.up * 0.6f, i2 + Vector3.up * WallTop, o + Vector3.up * WallTop, n);
                for (int j = 0; j < rings; j++)
                {
                    float t0 = EaveDeg * j / rings, t1 = EaveDeg * (j + 1) / rings;
                    b.Quad(M.Navy, Ell(a, t0, 0f), Ell(a, t0, Thick), Ell(a, t1, Thick), Ell(a, t1, 0f), n);
                }
            }
        }

        /// <summary>HGW-183: the near wall and the whole roof the cutaway leaves out, so first-person ride-along stands in a closed dome.</summary>
        public void BuildClosure(InteriorMeshBuilder b)
        {
            const int segs = 32;
            float ri = R - Thick;
            float c0 = CutA1, c1 = CutA0 + 360f;
            b.Cyl(M.Shell, Vector3.zero, R, 0.6f, WallTop, c0, c1, segs, true);
            b.Cyl(M.Panel, Vector3.zero, ri, FY, WallTop, c0, c1, segs, false);
            b.Cyl(M.Navy, Vector3.zero, ri - 0.01f, FY, FY + 0.14f, c0, c1, segs, false);
            b.Cyl(M.Navy, Vector3.zero, ri - 0.01f, FY + 2.92f, FY + 3.0f, c0, c1, segs, false);
            b.Cyl(M.Strip, Vector3.zero, ri - 0.012f, WallTop - 0.16f, WallTop - 0.08f, c0, c1, segs, false);
            CapPatch(b, c0, c1, 0f, EaveDeg, segs, 5);      // near eave
            CapPatch(b, 0f, 360f, EaveDeg, 90f, 64, 8);     // the cap above the eave, all round, to the crown
        }

        static void CapPatch(InteriorMeshBuilder b, float a0d, float a1d, float t0d, float t1d, int segs, int rings)
        {
            for (int j = 0; j < rings; j++)
            {
                float t0 = Mathf.Lerp(t0d, t1d, j / (float)rings), t1 = Mathf.Lerp(t0d, t1d, (j + 1) / (float)rings);
                for (int i = 0; i < segs; i++)
                {
                    float a0 = Mathf.Lerp(a0d, a1d, i / (float)segs), a1 = Mathf.Lerp(a0d, a1d, (i + 1) / (float)segs);
                    Vector3 n00 = EllN(a0, t0), n10 = EllN(a1, t0), n11 = EllN(a1, t1), n01 = EllN(a0, t1);
                    Vector3 nf = EllN((a0 + a1) * 0.5f, (t0 + t1) * 0.5f);
                    b.Quad(M.Shell, Ell(a0, t0, 0f), Ell(a1, t0, 0f), Ell(a1, t1, 0f), Ell(a0, t1, 0f), n00, n10, n11, n01, nf);
                    b.Quad(M.Panel, Ell(a0, t0, Thick), Ell(a1, t0, Thick), Ell(a1, t1, Thick), Ell(a0, t1, Thick), -n00, -n10, -n11, -n01, -nf);
                }
            }
        }

        static void BuildFloor(InteriorMeshBuilder b)
        {
            float rf = R - Thick;
            var c = new Vector3(0f, FY, 0f);
            b.Disc(M.Floor, c, rf - 0.3f, 64, true);
            b.Annulus(M.Navy, c, rf - 0.3f, rf, 0f, 360f, 64, true);           // navy trim ring
            b.Cyl(M.Steel, Vector3.zero, rf, 0.6f, FY, 0f, 360f, 64, true);    // floor edge
            // Panel seams (slate grid) inside the trim.
            for (int k = -2; k <= 2; k++)
            {
                float x = k * 1.1f;
                float half = Mathf.Sqrt(Mathf.Max(0f, (rf - 0.3f) * (rf - 0.3f) - x * x));
                if (half < 0.2f) continue;
                b.Box(M.Rib, new Vector3(x, FY + 0.003f, 0f), new Vector3(0.03f, 0.006f, half * 2f));
                b.Box(M.Rib, new Vector3(0f, FY + 0.003f, x), new Vector3(half * 2f, 0.006f, 0.03f));
            }
            // Round navy rug under the mess table, orange edge line.
            b.Disc(M.Navy, c + Vector3.up * 0.008f, 1.25f, 48, true);
            b.Annulus(M.Cushion, c + Vector3.up * 0.009f, 1.25f, 1.3f, 0f, 360f, 48, true);
        }

        static void BuildAirlock(InteriorMeshBuilder b)
        {
            float a = AirlockDeg;
            // Outside vestibule (the airlock module on the inflatable), beyond the wall.
            b.BoxRadial(M.Shell, a, 4.1f, 0f, 1.45f, 1.4f, 2.6f, 1.7f);
            b.BoxRadial(M.Navy, a, 4.1f, 0f, 2.68f, 1.44f, 0.12f, 1.74f);
            b.BoxRadial(M.Steel, a, 4.1f, 0f, 0.12f, 1.5f, 0.24f, 1.8f);
            // Inner door: navy frame, steel door with a window, green "pressurised" lamp and a keypad.
            float rd = R - Thick - 0.04f;
            float hw = 0.55f;
            b.BoxRadial(M.Navy, a, rd, -hw, FY + 1.1f, 0.12f, 2.2f, 0.1f);
            b.BoxRadial(M.Navy, a, rd, hw, FY + 1.1f, 0.12f, 2.2f, 0.1f);
            b.BoxRadial(M.Navy, a, rd, 0f, FY + 2.24f, 0.12f, 0.12f, 1.2f);
            b.BoxRadial(M.Steel, a, rd + 0.02f, 0f, FY + 1.07f, 0.05f, 2.12f, 1.0f);
            b.BoxRadial(M.Glass, a, rd - 0.01f, 0f, FY + 1.6f, 0.02f, 0.34f, 0.3f);
            b.BoxRadial(M.Hazard, a, rd - 0.01f, 0f, FY + 0.12f, 0.02f, 0.14f, 0.98f);
            b.BoxRadial(M.Green, a, rd - 0.02f, 0f, FY + 2.42f, 0.06f, 0.1f, 0.26f);
            b.BoxRadial(M.Screen, a + 13f, R - Thick - 0.03f, 0f, FY + 1.3f, 0.04f, 0.22f, 0.16f);
            // Hazard-striped landing inside the door.
            for (int k = 0; k < 6; k++)
                b.BoxRadial(k % 2 == 0 ? M.Hazard : M.Navy, a, 2.9f, -0.5f + 0.2f * k, FY + 0.012f, 0.5f, 0.012f, 0.2f);
        }

        static void BuildBunk(InteriorMeshBuilder b, float deg)
        {
            float rc = (BunkR0 + BunkR1) * 0.5f, len = BunkR1 - BunkR0, hw = BunkW * 0.5f;
            // Corner posts.
            foreach (float pr in new[] { BunkR0 + 0.04f, BunkR1 - 0.04f })
                foreach (float s in new[] { -hw + 0.03f, hw - 0.03f })
                    b.BoxRadial(M.Navy, deg, pr, s, FY + BunkPostH * 0.5f, 0.06f, BunkPostH, 0.06f);
            // Back panel against the wall, and the posts' top rails.
            b.BoxRadial(M.Panel, deg, BunkR1 - 0.02f, 0f, FY + BunkPostH * 0.5f, 0.03f, BunkPostH - 0.05f, BunkW - 0.1f);
            foreach (float s in new[] { -hw + 0.03f, hw - 0.03f })
                b.BoxRadial(M.Navy, deg, rc, s, FY + BunkPostH - 0.03f, len - 0.04f, 0.05f, 0.05f);
            foreach (bool upper in new[] { false, true })
            {
                float top = upper ? UpperTop : LowerTop;
                // deck, mattress, pillow (wall end), orange blanket fold (foot end)
                b.BoxRadial(M.Navy, deg, rc, 0f, FY + top - 0.15f, len - 0.04f, 0.06f, BunkW - 0.04f);
                b.BoxRadial(M.Bedding, deg, rc, 0f, FY + top - 0.06f, len - 0.1f, 0.12f, BunkW - 0.12f);
                b.BoxRadial(M.White, deg, BunkR1 - 0.3f, 0f, FY + top + 0.04f, 0.3f, 0.08f, BunkW - 0.3f);
                b.BoxRadial(M.Cushion, deg, BunkR0 + 0.3f, 0f, FY + top + 0.01f, 0.32f, 0.03f, BunkW - 0.1f);
                // warm reading light at the head of each berth
                b.BoxRadial(M.Strip, deg, BunkR1 - 0.06f, -hw + 0.16f, FY + top + 0.5f, 0.04f, 0.06f, 0.18f);
                // long side rails near the head (open at the foot so the berth reads as a bunk you climb into)
                float railY = FY + top + (upper ? 0.14f : 0.0f);
                if (upper)
                    foreach (float s in new[] { -hw + 0.02f, hw - 0.02f })
                        b.BoxRadial(M.Navy, deg, BunkR1 - 0.65f, s, railY, 1.2f, 0.05f, 0.03f);
            }
            // Foot board and two ladder rungs at the inner end.
            b.BoxRadial(M.Navy, deg, BunkR0 + 0.03f, 0f, FY + 0.38f, 0.04f, 0.2f, BunkW - 0.06f);
            b.BoxRadial(M.Steel, deg, BunkR0 + 0.03f, 0f, FY + 0.85f, 0.03f, 0.03f, BunkW - 0.06f);
            b.BoxRadial(M.Steel, deg, BunkR0 + 0.03f, 0f, FY + 1.18f, 0.03f, 0.03f, BunkW - 0.06f);
            // Storage cabinet on the wall above the bunk: panel body, navy doors.
            float rw = R - Thick - 0.09f;
            b.BoxRadial(M.Panel, deg, rw, 0f, FY + 2.5f, 0.16f, 0.7f, BunkW);
            b.BoxRadial(M.Navy, deg, rw - 0.085f, -0.21f, FY + 2.5f, 0.01f, 0.6f, 0.36f);
            b.BoxRadial(M.Navy, deg, rw - 0.085f, 0.21f, FY + 2.5f, 0.01f, 0.6f, 0.36f);
            b.BoxRadial(M.Strip, deg, rw - 0.03f, 0f, FY + 2.13f, 0.1f, 0.02f, BunkW - 0.1f); // under-cabinet light over the upper berth
        }

        static void BuildLocker(InteriorMeshBuilder b, float deg, float w, int index)
        {
            const float depth = 0.45f, h = 2.0f;
            float r = R - Thick - 0.02f - depth * 0.5f;
            b.BoxRadial(M.Panel, deg, r, 0f, FY + h * 0.5f, depth, h, w);
            // two navy doors with a slate seam, small name plate (orange) on each
            b.BoxRadial(M.Navy, deg, r - depth * 0.5f - 0.005f, 0f, FY + 1.02f, 0.01f, 1.9f, w - 0.06f);
            b.BoxRadial(M.Rib, deg, r - depth * 0.5f - 0.01f, 0f, FY + 1.02f, 0.01f, 1.9f, 0.015f);
            b.BoxRadial(M.Cushion, deg, r - depth * 0.5f - 0.012f, -w * 0.25f, FY + 1.7f, 0.01f, 0.05f, 0.12f);
            b.BoxRadial(M.Cushion, deg, r - depth * 0.5f - 0.012f, w * 0.25f, FY + 1.7f, 0.01f, 0.05f, 0.12f);
            // wall screen above (comms / colony status)
            if (index > 0 && index < 5)
                b.BoxRadial(M.Screen, deg, R - Thick - 0.03f, 0f, FY + 2.45f, 0.03f, 0.34f, 0.5f);
        }

        static void BuildMess(InteriorMeshBuilder b)
        {
            var c = new Vector3(0f, FY, 0f);
            b.Disc(M.Steel, c + Vector3.up * 0.02f, 0.28f, 24, true);
            b.Cyl(M.Steel, c, 0.28f, 0f, 0.02f, 0f, 360f, 24, true);
            b.Cyl(M.Steel, c, 0.07f, 0.02f, TableTop - 0.04f, 0f, 360f, 12, true);
            b.Disc(M.White, c + Vector3.up * TableTop, TableR, 40, true);
            b.Disc(M.Navy, c + Vector3.up * (TableTop - 0.04f), TableR, 40, false);
            b.Cyl(M.Navy, c, TableR, TableTop - 0.04f, TableTop, 0f, 360f, 40, true);
            // a water bottle and a tablet on the table
            b.Cyl(M.Glass, c + new Vector3(0.12f, 0f, 0.1f), 0.035f, TableTop, TableTop + 0.2f, 0f, 360f, 10, true);
            b.Box(M.Screen, c + new Vector3(-0.18f, TableTop + 0.006f, -0.05f), new Vector3(0.22f, 0.012f, 0.16f), 20f);
            foreach (float deg in StoolDeg)
            {
                Vector3 p = InteriorMeshBuilder.Polar(deg, StoolRing, 0f, FY);
                b.Disc(M.Steel, p + Vector3.up * 0.015f, 0.16f, 16, true);
                b.Cyl(M.Steel, p, 0.16f, 0f, 0.015f, 0f, 360f, 16, true);
                b.Cyl(M.Steel, p, 0.035f, 0.015f, StoolTop - 0.07f, 0f, 360f, 8, true);
                b.Cyl(M.Navy, p, 0.18f, StoolTop - 0.07f, StoolTop, 0f, 360f, 16, true);
                b.Disc(M.Cushion, p + Vector3.up * StoolTop, 0.18f, 16, true);
                b.Disc(M.Navy, p + Vector3.up * (StoolTop - 0.07f), 0.18f, 16, false);
            }
        }

        static void BuildGalley(InteriorMeshBuilder b)
        {
            // Low galley counter on the open side (stays below eye line so the room reads from the cut).
            float a = GalleyDeg, r = 2.65f;
            b.BoxRadial(M.Panel, a, r, 0f, FY + 0.45f, 0.6f, 0.9f, 1.4f);
            b.BoxRadial(M.White, a, r, 0f, FY + 0.92f, 0.66f, 0.04f, 1.46f);
            b.BoxRadial(M.Navy, a, r - 0.305f, 0f, FY + 0.46f, 0.01f, 0.78f, 1.3f);
            b.BoxRadial(M.Steel, a, r + 0.05f, -0.35f, FY + 1.1f, 0.3f, 0.32f, 0.36f);   // food rehydrator
            b.BoxRadial(M.Screen, a, r - 0.11f, -0.35f, FY + 1.12f, 0.01f, 0.12f, 0.2f);
            b.BoxRadial(M.Glass, a, r + 0.05f, 0.25f, FY + 1.08f, 0.22f, 0.28f, 0.22f);   // water dispenser
            b.Cyl(M.Plant, InteriorMeshBuilder.Polar(a, r, 0.55f, FY + 0.94f), 0.09f, 0f, 0.16f, 0f, 360f, 10, true); // herb pot
            // Two supply crates near the airlock side, low.
            b.BoxRadial(M.Steel, 215f, 2.55f, 0f, FY + 0.22f, 0.55f, 0.44f, 0.7f);
            b.BoxRadial(M.Hazard, 215f, 2.55f, 0f, FY + 0.445f, 0.56f, 0.01f, 0.71f);
            b.BoxRadial(M.Steel, 215f, 2.5f, 0.05f, FY + 0.62f, 0.42f, 0.34f, 0.5f);
        }
    }
}

