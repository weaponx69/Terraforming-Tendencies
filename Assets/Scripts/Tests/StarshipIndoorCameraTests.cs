using NUnit.Framework;
using GameDevTV.RTS.MainGame;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>
    /// Indoor F-control camera stability: a multi-room, multi-deck walk (Bunks -> stair -> Galley -> Airlock -> stair -> Cockpit)
    /// with sharp turns and bulkhead approaches. The follow camera is the damped focus plus the fixed orbit offset the
    /// MainGame camera uses; the upper deck lift and the lower-deck latch are stepped with the runtime rules.
    /// </summary>
    public class StarshipIndoorCameraTests
    {
        const float Dt = 1f / 60f;
        const float FollowSharpness = 7f;
        const float Lift = 0.45f; // MainGameSpectate.DotGroundLift
        // Camera offset from the focus measured in play at the ship cutaway zoom (world units).
        // Open side of the cutaway for far = 1 is interior z < 0.
        static Vector3 CamOffsetFor(float far) => new Vector3(0f, 2.05f, -5.10f * far);
        const float MaxCamStep = 0.05f;   // world units per frame (~0.12 m)
        const float MaxAngleStep = 1.0f;  // degrees per frame
        const float MaxLiftStep = 0.06f;  // fraction of the lift per frame

        static int LastBlocked;

        struct Frame { public Vector3 Dot; public Vector3 Ship; }

        static Frame[] Walk(float far)
        {
            // Waypoints in ship metres (x, y, zf). z is multiplied by far.
            Vector3 P(float x, float y, float zf) => new Vector3(x, y, zf * far);
            float lo = StarshipInteriorDeck.LowerY, up = StarshipInteriorDeck.UpperY;
            var wp = new System.Collections.Generic.List<Vector3>
            {
                P(-18f, up, 1.0f),   // Bunks
                P(-12f, up, -0.2f),  // toward lounge, sharp turn
                P(-9.6f, up, 1.1f),  // stair top
                P(-4.0f, lo, 1.1f),  // down the stair
                P(-4.0f, lo, -1.9f), // corridor
                P(6f, lo, -1.9f),    // Galley corridor
                P(8.5f, lo, 1.2f),   // Galley, bulkhead side
                P(6f, lo, -1.9f),
                P(0f, lo, -1.9f),    // Airlock
                P(0f, lo, 1.0f),     // sharp turn to the far wall
                P(0f, lo, -1.9f),
                P(-4.0f, lo, -1.9f),
                P(-4.0f, lo, 1.1f),  // stair bottom
                P(-9.6f, up, 1.1f),  // up the stair
                P(-9.6f, up, -0.3f),
                P(0f, up, -0.3f),    // Lounge
                P(4.5f, up, -0.3f),
                P(6f, up, 0.5f),     // Cockpit
                P(11f, up, 0f),
                P(12.5f, up, 1.0f),  // nose, hugging the hull
            };
            // Build a clamped path: walk in small steps through the deck clamp so walls / stairs are respected.
            // Expand each leg through the game's indoor router so the walk uses the corridor doorways and the stair.
            var route = new System.Collections.Generic.List<Vector3>();
            var leg = new System.Collections.Generic.List<Vector3>();
            Vector3 start = StarshipInteriorDeck.Clamp(wp[0], far);
            Vector3 from = start;
            for (int w = 1; w < wp.Count; w++)
            {
                StarshipInteriorDeck.PathTo(from, wp[w], far, leg);
                route.AddRange(leg);
                from = wp[w];
            }
            var frames = new System.Collections.Generic.List<Frame>();
            Vector3 cur = start;
            int blocked = 0;
            float speed = 0.7f / 0.4f; // ControlWalkSpeed world units/s -> ship metres/s
            for (int w = 0; w < route.Count; w++)
            {
                Vector3 goal = route[w];
                int guard = 0;
                while (guard++ < 4000)
                {
                    Vector3 d = goal - cur; d.y = 0f;
                    if (d.magnitude < 0.12f) break;
                    Vector3 want = cur + d.normalized * speed * Dt;
                    Vector3 next = StarshipInteriorDeck.Clamp(cur, want, far);
                    Vector3 moved = next - cur; moved.y = 0f;
                    cur = next;
                    frames.Add(new Frame { Ship = cur });
                    if (moved.magnitude < speed * Dt * 0.2f) { blocked++; break; }
                }
            }
            LastBlocked = blocked;
            return frames.ToArray();
        }

        static void RunWalk(float far, out float maxCamStep, out float maxAngleStep, out float maxLiftStep, out int deckFlips, out float minOpenSide)
        {
            var path = Walk(far);
            maxCamStep = 0f; maxAngleStep = 0f; maxLiftStep = 0f; deckFlips = 0; minOpenSide = float.MaxValue;
            Vector3 focus = Vector3.zero; bool placed = false;
            Vector3 prevCam = Vector3.zero, prevFwd = Vector3.zero; bool havePrev = false;
            bool latch = StarshipInteriorDeck.DeckAtY(path[0].Ship.y) == 0;
            bool prevLatch = latch;
            float lift = latch ? 1f : 0f;
            float prevLift = lift;
            // Ship frame: identity, 0.4 world units per metre (orientation does not matter for step sizes).
            foreach (var f in path)
            {
                Vector3 dot = f.Ship * 0.4f + Vector3.up * Lift;
                Vector3 target = dot - Vector3.up * Lift;
                float k = placed ? 1f - Mathf.Exp(-FollowSharpness * Dt) : 1f;
                focus = Vector3.Lerp(focus, target, k);
                placed = true;
                Vector3 cam = focus + CamOffsetFor(far);
                Vector3 fwd = (focus + Vector3.up * 0.5f - cam).normalized;
                latch = MainGameSpectate.LowerDeckLatch(latch, f.Ship.y);
                if (latch != prevLatch) { deckFlips++; prevLatch = latch; }
                float want = latch ? 1f : 0f;
                lift = Mathf.MoveTowards(lift, want, Dt / MainGameStarshipInterior.UpperDeckLiftSeconds);
                maxLiftStep = Mathf.Max(maxLiftStep, Mathf.Abs(lift - prevLift));
                prevLift = lift;
                // Open side: interior local z * far < 0. With identity frame, local z = world z / 0.4.
                float camZ = cam.z / 0.4f;
                minOpenSide = Mathf.Min(minOpenSide, -camZ * far);
                if (havePrev)
                {
                    maxCamStep = Mathf.Max(maxCamStep, Vector3.Distance(cam, prevCam));
                    maxAngleStep = Mathf.Max(maxAngleStep, Vector3.Angle(fwd, prevFwd));
                }
                prevCam = cam; prevFwd = fwd; havePrev = true;
            }
        }

        [Test]
        public void IndoorWalk_CameraMovesSmoothly_NoPositionOrAngleSnaps()
        {
            foreach (float far in new[] { 1f, -1f })
            {
                RunWalk(far, out float camStep, out float angStep, out float liftStep, out int flips, out float minSide);
                Assert.Less(camStep, MaxCamStep, "camera position jump per frame, far=" + far);
                Assert.Less(angStep, MaxAngleStep, "camera angle snap per frame, far=" + far);
                Assert.Less(liftStep, MaxLiftStep, "upper deck lift step per frame, far=" + far);
                Assert.LessOrEqual(flips, 3, "deck visibility should change at most once per stair trip, far=" + far);
                Assert.Greater(minSide, 0f, "camera stays on the open cutaway side, far=" + far);
            }
        }

        [Test]
        public void IndoorWalk_VisitsBothDecksAndTheStair()
        {
            var path = Walk(1f);
            bool lower = false, upper = false, stair = false, cockpit = false;
            foreach (var f in path)
            {
                if (Mathf.Abs(f.Ship.y - StarshipInteriorDeck.LowerY) < 0.02f) lower = true;
                else if (Mathf.Abs(f.Ship.y - StarshipInteriorDeck.UpperY) < 0.02f) { upper = true; if (f.Ship.x > 5f) cockpit = true; }
                else stair = true;
            }
            float minX = 99f, maxX = -99f;
            foreach (var f in path) { minX = Mathf.Min(minX, f.Ship.x); maxX = Mathf.Max(maxX, f.Ship.x); }
            Assert.IsTrue(lower && upper && stair && cockpit, $"lower={lower} upper={upper} stair={stair} cockpit={cockpit} frames={path.Length} blocked={LastBlocked} x={minX}..{maxX} end={path[path.Length-1].Ship}");
        }

        [Test]
        public void LowerDeckLatch_HasHysteresisAroundTheStairMidpoint()
        {
            float mid = (StarshipInteriorDeck.LowerY + StarshipInteriorDeck.UpperY) * 0.5f;
            float h = MainGameSpectate.DeckLatchHysteresis;
            Assert.IsTrue(MainGameSpectate.LowerDeckLatch(true, mid + h * 0.5f), "stays lower inside the band");
            Assert.IsFalse(MainGameSpectate.LowerDeckLatch(true, mid + h + 0.01f), "leaves lower above the band");
            Assert.IsFalse(MainGameSpectate.LowerDeckLatch(false, mid - h * 0.5f), "stays upper inside the band");
            Assert.IsTrue(MainGameSpectate.LowerDeckLatch(false, mid - h - 0.01f), "enters lower below the band");
            // Oscillating around the midpoint never flickers.
            bool s = false; int flips = 0;
            for (int i = 0; i < 40; i++)
            {
                bool n = MainGameSpectate.LowerDeckLatch(s, mid + ((i & 1) == 0 ? 0.1f : -0.1f));
                if (n != s) flips++;
                s = n;
            }
            Assert.AreEqual(0, flips);
        }

        [Test]
        public void KeepCameraOnOpenSide_PushesACrossedCameraBackToTheOpenSide()
        {
            // far = 1: open side is -z.
            Assert.AreEqual(-10f, MainGameSpectate.KeepCameraOnOpenSide(-10f, -1f, 1f, 1.5f), 1e-4f, "already open: unchanged");
            Assert.AreEqual(-2.5f, MainGameSpectate.KeepCameraOnOpenSide(6f, -1f, 1f, 1.5f), 1e-4f, "crossed: pushed to open side");
            // far = -1: open side is +z.
            Assert.AreEqual(10f, MainGameSpectate.KeepCameraOnOpenSide(10f, 1f, -1f, 1.5f), 1e-4f);
            Assert.AreEqual(2.5f, MainGameSpectate.KeepCameraOnOpenSide(-6f, 1f, -1f, 1.5f), 1e-4f);
        }
    }
}
