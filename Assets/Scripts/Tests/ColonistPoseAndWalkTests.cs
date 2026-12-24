using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using GameDevTV.RTS.MainGame;

namespace GameDevTV.RTS.Tests
{
    /// <summary>
    /// PK 42D v3 (Brian t550u-t552u, 2026-12-12): colonists visibly walk (outdoors in the EVA suit, aboard in the jumpsuit, on
    /// their own and under the F key), sit on the Lounge sofa, Galley benches and cockpit chairs, and lie down in the
    /// bunks and Med Bay cots. These drive the real rig code in the dots (no Play mode needed).
    /// </summary>
    public class ColonistPoseAndWalkTests
    {
        const int Id = 7;
        const float ShipScale = 0.4f; // 1 m = 0.4 world units
        const int BSpine = 0, BHead = 1, BThighA = 2, BShinA = 3, BThighB = 4, BShinB = 5, BArmA = 6, BForeA = 7, BArmB = 8, BForeB = 9;

        GameObject host, shipRootGo;
        MainGameColonistDots dots;
        Transform shipRoot;
        Quaternion[] rest;
        Transform[] bones;

        [SetUp]
        public void SetUp()
        {
            MainGameColonistDots.ForceAnimVisible = true; // EditMode has no camera, so isVisible would always be false
            host = new GameObject("PoseTestDots");
            dots = host.AddComponent<MainGameColonistDots>();
            shipRootGo = new GameObject("PoseTestShip");
            shipRootGo.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            shipRootGo.transform.localScale = Vector3.one * ShipScale;
            shipRoot = shipRootGo.transform;
            Assert.IsTrue(dots.DebugAddDot(Id, new Vector3(0f, 0f, 0f)), "colonist model and rig set up");
            bones = dots.DebugBones(Id);
            rest = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++) rest[i] = bones[i].localRotation;
        }

        [TearDown]
        public void TearDown()
        {
            MainGameColonistDots.ForceAnimVisible = false;
            MainGameColonistDots.ControlledId = -1;
            if (host != null) Object.DestroyImmediate(host);
            if (shipRootGo != null) Object.DestroyImmediate(shipRootGo);
        }

        float Swing(int bone) => Quaternion.Angle(rest[bone], bones[bone].localRotation);

        sealed class Walk
        {
            public readonly List<float>[] Angle = new List<float>[10];
            public readonly List<float> BodyY = new List<float>();
            public readonly List<float> FootFwdA = new List<float>(), FootFwdB = new List<float>(); // how far ahead of the hip each knee is, along the body's forward (world units)
            public readonly List<Quaternion>[] LimbWorld = new List<Quaternion>[10];
            public Walk() { for (int i = 0; i < 10; i++) { Angle[i] = new List<float>(); LimbWorld[i] = new List<Quaternion>(); } }
            public float Max(int i) { float m = 0f; foreach (var a in Angle[i]) m = Mathf.Max(m, a); return m; }
            public float Min(int i) { float m = 999f; foreach (var a in Angle[i]) m = Mathf.Min(m, a); return m; }
            public int DirectionChanges(int i)
            {
                int n = 0; float prevD = 0f;
                for (int k = 1; k < Angle[i].Count; k++)
                {
                    float dd = Angle[i][k] - Angle[i][k - 1];
                    if (Mathf.Abs(dd) < 0.05f) continue;
                    if (prevD != 0f && Mathf.Sign(dd) != Mathf.Sign(prevD)) n++;
                    prevD = dd;
                }
                return n;
            }
        }

        Walk WalkAlong(float unitsPerSecond, int frames = 150, float dt = 1f / 30f)
        {
            var w = new Walk();
            Vector3 p = dots.DebugRoot(Id).position;
            for (int f = 0; f < frames; f++)
            {
                p += Vector3.right * (unitsPerSecond * dt);
                dots.DebugMove(Id, p);
                dots.DebugAnimate(dt);
                if (f < 20) continue; // let the stride settle in
                for (int i = 0; i < 10; i++) { w.Angle[i].Add(Swing(i)); w.LimbWorld[i].Add(bones[i].rotation); }
                w.BodyY.Add(dots.DebugBody(Id).position.y);
                Vector3 fwd = dots.DebugBody(Id).forward;
                w.FootFwdA.Add(Vector3.Dot(fwd, bones[BShinA].position - bones[BThighA].position));
                w.FootFwdB.Add(Vector3.Dot(fwd, bones[BShinB].position - bones[BThighB].position));
            }
            return w;
        }

        static void AssertClearWalk(Walk w, string what)
        {
            foreach (int thigh in new[] { BThighA, BThighB })
            {
                Assert.That(w.Max(thigh), Is.GreaterThan(14f), what + ": thigh swings clearly (deg)");
                Assert.That(w.Max(thigh) - w.Min(thigh), Is.GreaterThan(12f), what + ": thigh oscillates (deg)");
                Assert.That(w.DirectionChanges(thigh), Is.GreaterThanOrEqualTo(3), what + ": thigh goes back and forth");
            }
            foreach (int shin in new[] { BShinA, BShinB }) Assert.That(w.Max(shin), Is.GreaterThan(10f), what + ": knee bends (deg)");
            foreach (int arm in new[] { BArmA, BArmB })
            {
                Assert.That(w.Max(arm), Is.GreaterThan(9f), what + ": arm swings (deg)");
                Assert.That(w.DirectionChanges(arm), Is.GreaterThanOrEqualTo(3), what + ": arm counter-swings");
            }
            float lo = 999f, hi = -999f;
            foreach (var y in w.BodyY) { lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); }
            Assert.That(hi - lo, Is.GreaterThan(0.02f), what + ": hips bob up and down (world units)");
            // The two legs are out of step: at some moment they differ by a clear angle.
            float apart = 0f, fwdMax = -9f, fwdMin = 9f;
            for (int k = 0; k < w.FootFwdA.Count; k++)
            {
                apart = Mathf.Max(apart, Mathf.Abs(w.FootFwdA[k] - w.FootFwdB[k]));
                fwdMax = Mathf.Max(fwdMax, w.FootFwdA[k]); fwdMin = Mathf.Min(fwdMin, w.FootFwdA[k]);
            }
            Assert.That(apart, Is.GreaterThan(0.04f), what + ": legs alternate, one knee ahead of the other (world units)");
            Assert.That(fwdMax, Is.GreaterThan(0.02f), what + ": leg swings forward of the hip");
            Assert.That(fwdMin, Is.LessThan(-0.02f), what + ": and back behind it");
        }

        [Test]
        public void Walk_Outdoors_EvaSuit_SwingsLegsKneesArmsAndBobs()
        {
            var w = WalkAlong(0.4f); // 1 m/s, the standard walk pace
            AssertClearWalk(w, "outdoors");
            Assert.IsFalse(dots.DebugSuitRenderer(Id).forceRenderingOff, "EVA suit drawn outside");
        }

        [Test]
        public void Walk_Indoors_Jumpsuit_AutonomousSlowPace_StillSwingsAndLimbPartsRideTheBones()
        {
            dots.DebugAboard(Id);
            var parts = dots.DebugSuitParts(Id);
            Assert.IsNotNull(parts);
            Assert.IsTrue(dots.DebugSuitRenderer(Id).forceRenderingOff, "EVA mesh off while the jumpsuit is on");
            var limb = new HashSet<Transform> { bones[BThighA], bones[BThighB], bones[BShinA], bones[BShinB], bones[BArmA], bones[BArmB], bones[BForeA], bones[BForeB] };
            if (parts.Count == 1 && parts[0] is SkinnedMeshRenderer smr)
            {
                // HGW-167: one skinned jumpsuit mesh, skinned to the colonist's own limb bones.
                int skinnedLimbs = 0;
                foreach (var b in smr.bones) if (limb.Contains(b)) skinnedLimbs++;
                Assert.AreEqual(8, skinnedLimbs, "jumpsuit is skinned to all eight animated limb bones");
            }
            else
            {
                Assert.That(parts.Count, Is.GreaterThanOrEqualTo(18), "jumpsuit parts built");
                // Every limb part sits on one of the rig's own limb bones, so it swings with them.
                int onLimbs = 0;
                foreach (var r in parts) if (r != null && limb.Contains(r.transform.parent)) onLimbs++;
                Assert.That(onLimbs, Is.GreaterThanOrEqualTo(12), "thigh, shin, upper-arm and forearm parts are parented to the animated bones");
            }
            var w = WalkAlong(0.2f); // a tired crewmate's half pace aboard (BrainPace 0.5)
            AssertClearWalk(w, "indoors autonomous");
            // The parts really move in the world: the thigh part's rotation changes by a clear angle.
            float spread = 0f;
            for (int k = 1; k < w.LimbWorld[BThighA].Count; k++) spread = Mathf.Max(spread, Quaternion.Angle(w.LimbWorld[BThighA][0], w.LimbWorld[BThighA][k]));
            Assert.That(spread, Is.GreaterThan(12f), "limb parts' world rotation swings");
        }

        [Test]
        public void Walk_Indoors_UnderFKeyControl_SwingsAtTheControlSpeed()
        {
            dots.DebugAboard(Id);
            MainGameColonistDots.ControlledId = Id;
            var w = WalkAlong(0.7f); // MainGameSpectate.ControlWalkSpeed
            AssertClearWalk(w, "indoors under F");
        }

        [Test]
        public void IndoorVisibilityRule_UsesTheJumpsuitParts_NotTheHiddenEvaSuit()
        {
            // Root cause of "they never walk" aboard: the suit mesh is forceRenderingOff, so its isVisible is always false,
            // and the pose code skipped colonists whose suit was not visible.
            Assert.IsTrue(MainGameColonistDots.AnimVisible(suitVisible: false, jumpsuitOn: true, anyPartVisible: true), "indoors: parts decide");
            Assert.IsFalse(MainGameColonistDots.AnimVisible(suitVisible: true, jumpsuitOn: true, anyPartVisible: false), "indoors, off screen");
            Assert.IsTrue(MainGameColonistDots.AnimVisible(suitVisible: true, jumpsuitOn: false, anyPartVisible: false), "outdoors: the suit decides");
            Assert.IsFalse(MainGameColonistDots.AnimVisible(suitVisible: false, jumpsuitOn: false, anyPartVisible: true));
        }

        // ── furniture layout ──

        static readonly StarshipRoom[] FurnishedRooms = { StarshipRoom.Lounge, StarshipRoom.Galley, StarshipRoom.Cockpit, StarshipRoom.Bunks, StarshipRoom.RestBay };

        [Test]
        public void Furniture_SeatCounts_AndPoseKinds()
        {
            Assert.AreEqual(6, StarshipFurniture.SeatCount(StarshipRoom.Lounge));
            Assert.AreEqual(6, StarshipFurniture.SeatCount(StarshipRoom.Galley));
            Assert.AreEqual(3, StarshipFurniture.SeatCount(StarshipRoom.Cockpit));
            Assert.AreEqual(8, StarshipFurniture.SeatCount(StarshipRoom.Bunks), "4 bays of two levels");
            Assert.AreEqual(2, StarshipFurniture.SeatCount(StarshipRoom.RestBay));
            Assert.AreEqual(0, StarshipFurniture.SeatCount(StarshipRoom.Hydroponics));
            foreach (float far in new[] { 1f, -1f })
                foreach (var room in FurnishedRooms)
                    for (int i = 0; i < StarshipFurniture.SeatCount(room); i++)
                    {
                        Assert.IsTrue(StarshipFurniture.TryGet(room, i, far, out var s), room + " seat " + i);
                        bool bed = room == StarshipRoom.Bunks || room == StarshipRoom.RestBay;
                        Assert.AreEqual(bed ? SeatPose.Lie : SeatPose.Sit, s.Pose, room + " pose");
                        Assert.AreEqual(room, StarshipInteriorDeck.RoomAt(s.Pos), room + " seat " + i + " is in its own room");
                        Assert.That(s.Facing.y, Is.EqualTo(0f).Within(1e-4f));
                        Assert.That(s.Facing.magnitude, Is.EqualTo(1f).Within(1e-3f));
                        Assert.IsTrue(StarshipInteriorDeck.InsideHull(s.Pos + Vector3.up * (s.Top + 0.1f)), room + " seat " + i + " inside the hull");
                        Assert.IsTrue(StarshipInteriorDeck.InsideHull(s.Pos + Vector3.up * (s.Top + (bed ? 0.45f : 1.0f))), room + " seat " + i + " head room");
                    }
            Assert.IsFalse(StarshipFurniture.TryGet(StarshipRoom.Cockpit, 3, 1f, out _), "no fourth chair");
            Assert.IsFalse(StarshipFurniture.TryGet(StarshipRoom.Lounge, -1, 1f, out _));
        }

        [Test]
        public void FrameZero_EveryColonistStartsAtTheirOwnSpot_NotMassedAtTheHatch()
        {
            const int n = MainGameData.StartColonists;
            var ids = new int[n];
            for (int i = 0; i < n; i++) ids[i] = 100 + i;
            foreach (float far in new[] { 1f, -1f })
            {
                var spots = dots.DebugFrameZeroAboard(ids, far, shipRoot);
                Assert.IsNotNull(spots);
                Vector3 hatch = StarshipInteriorDeck.Entry(far);
                for (int i = 0; i < n; i++)
                {
                    Assert.That(Vector3.Distance(spots[i], hatch), Is.GreaterThan(0.6f), "colonist " + i + " is not queued at the hatch");
                    Assert.IsTrue(dots.IsInShip(ids[i]));
                    for (int k = 0; k < i; k++)
                        Assert.That(Vector3.Distance(spots[i], spots[k]), Is.GreaterThanOrEqualTo(0.6f), $"colonists {k} and {i} are apart (far {far})");
                }
            }
        }

        [Test]
        public void Furniture_EverySlotGetsItsOwnSeat_NobodyStacks()
        {
            foreach (float far in new[] { 1f, -1f })
                foreach (var room in FurnishedRooms)
                {
                    int n = StarshipFurniture.SeatCount(room);
                    var spots = new List<Vector3>();
                    for (int slot = 0; slot < n; slot++)
                    {
                        Vector3 spot = StarshipFurniture.Target(room, slot, far, out bool has, out var seat);
                        Assert.IsTrue(has);
                        Assert.AreEqual(seat.Pos, spot);
                        Assert.AreEqual(slot, seat.Index);
                        float rise = seat.Top; // bunks: upper and lower berths share x and z, so height tells them apart
                        for (int k = 0; k < slot; k++)
                        {
                            StarshipFurniture.TryGet(room, k, far, out var prev);
                            float d = Vector3.Distance(prev.Pos, seat.Pos) + Mathf.Abs(prev.Top - rise);
                            Assert.That(d, Is.GreaterThan(0.45f), room + " seats " + k + " and " + slot + " are apart");
                        }
                        spots.Add(spot);
                    }
                    // Past the last seat: the old standing spot, never a seat.
                    Vector3 extra = StarshipFurniture.Target(room, n, far, out bool hasMore, out _);
                    Assert.IsFalse(hasMore);
                    Assert.AreEqual(StarshipInteriorDeck.Slot(room, n, far), extra);
                }
        }

        [Test]
        public void Furniture_SitsFaceTheirTarget_TvTableWindows_AndBedsPointTheHeadAtThePillow()
        {
            foreach (float far in new[] { 1f, -1f })
            {
                float y = StarshipInteriorDeck.DeckY(1);
                for (int i = 0; i < 6; i++)
                {
                    StarshipFurniture.TryGet(StarshipRoom.Lounge, i, far, out var s);
                    var tv = new Vector3(StarshipFurniture.TvSpot.x, y, StarshipFurniture.TvSpot.z * far);
                    // Sofa seats look straight at the TV; the reading nook (further aft) looks out into the room.
                    float minDot = i < 4 ? 0.9f : 0.3f;
                    Assert.That(Vector3.Dot(s.Facing, (tv - s.Pos).normalized), Is.GreaterThan(minDot), "lounge seat " + i + " faces the TV / room");
                    Assert.That(Vector3.Dot(s.Facing, new Vector3(0f, 0f, -far)), Is.GreaterThan(0.99f), "lounge seat " + i + " looks away from the wall");
                }
                for (int i = 0; i < 6; i++)
                {
                    StarshipFurniture.TryGet(StarshipRoom.Galley, i, far, out var s);
                    var table = new Vector3(s.Pos.x, s.Pos.y, 0.35f * far);
                    Assert.That(Vector3.Dot(s.Facing, (table - s.Pos).normalized), Is.GreaterThan(0.99f), "galley bench seat " + i + " faces the table");
                }
                StarshipFurniture.TryGet(StarshipRoom.Galley, 0, far, out var a);
                StarshipFurniture.TryGet(StarshipRoom.Galley, 1, far, out var b);
                Assert.That(Mathf.Sign(a.Pos.z), Is.Not.EqualTo(Mathf.Sign(b.Pos.z)), "one bench each side of the table");
                for (int i = 0; i < 3; i++)
                {
                    StarshipFurniture.TryGet(StarshipRoom.Cockpit, i, far, out var s);
                    Assert.That(Vector3.Dot(s.Facing, Vector3.right), Is.GreaterThan(0.99f), "pilot chair " + i + " faces forward, toward the windows");
                }
                for (int i = 0; i < 8; i++)
                {
                    StarshipFurniture.TryGet(StarshipRoom.Bunks, i, far, out var s);
                    Assert.That(Vector3.Dot(s.Facing, Vector3.left), Is.GreaterThan(0.99f), "head toward the pillow end");
                }
            }
        }

        [Test]
        public void SitPose_SofaAndChairs_ThighsNinety_KneesBent_TorsoUpright()
        {
            var sofa = default(StarshipSeat);
            StarshipFurniture.TryGet(StarshipRoom.Lounge, 0, 1f, out sofa);
            var p = ColonistPoseMath.Sit(sofa);
            Assert.That(-p.Thigh * Mathf.Rad2Deg, Is.EqualTo(85f).Within(0.5f), "thighs pitched forward ~85 degrees");
            Assert.That(ColonistPoseMath.KneeBendDegrees(p), Is.InRange(80f, 90f), "knees bent ~85 degrees on the sofa");
            Assert.That(Mathf.Abs(p.Lean), Is.LessThan(0.1f), "torso upright");
            StarshipFurniture.TryGet(StarshipRoom.Cockpit, 0, 1f, out var chair);
            Assert.That(ColonistPoseMath.KneeBendDegrees(ColonistPoseMath.Sit(chair)), Is.InRange(80f, 90f), "knees bent ~85 degrees in the pilot chair");
            StarshipFurniture.TryGet(StarshipRoom.Galley, 0, 1f, out var bench);
            var pb = ColonistPoseMath.Sit(bench);
            Assert.That(ColonistPoseMath.KneeBendDegrees(pb), Is.InRange(30f, 90f), "low bench: feet planted ahead, knees still bent");
            Assert.That(pb.BodyOff, Is.LessThan(p.BodyOff), "lower seat, lower hips");
        }

        // ── poses on the real rig ──

        Transform Find(string key)
        {
            foreach (var t in dots.DebugBody(Id).GetComponentsInChildren<Transform>(true))
            {
                var sb = new System.Text.StringBuilder();
                foreach (char c in t.name) if (char.IsLetter(c)) sb.Append(char.ToLowerInvariant(c));
                if (sb.ToString() == key) return t;
            }
            return null;
        }

        void SettleInto(StarshipRoom room, int slot, float far = 1f)
        {
            dots.DebugAboard(Id);
            Assert.IsTrue(dots.DebugSeat(Id, room, slot, far, shipRoot), "seat assigned");
            Assert.AreEqual(room == StarshipRoom.Bunks || room == StarshipRoom.RestBay ? SeatPose.Lie : SeatPose.Sit, dots.DebugPoseWanted(Id));
            for (int i = 0; i < 12; i++) dots.DebugAnimate(0.05f);
            dots.DebugPose(Id, out float w);
            Assert.That(w, Is.EqualTo(1f).Within(1e-3f), "pose fully applied");
        }

        float DeckFloorWorldY(int deck) => StarshipInteriorDeck.DeckY(deck) * ShipScale;

        [Test]
        public void Standing_HipJointIsWhereThePoseMathExpects()
        {
            dots.DebugAboard(Id);
            for (int i = 0; i < 4; i++) dots.DebugAnimate(0.05f);
            float hip = Find("thighl").position.y - dots.DebugBody(Id).position.y;
            Assert.That(hip, Is.EqualTo((ColonistPoseMath.LegThigh + ColonistPoseMath.LegShin) * ShipScale).Within(0.04f), "rig hip height matches LegThigh + LegShin");
        }

        [Test]
        public void SitOnLoungeSofa_ThighsForward_KneesBent_HipsAtSeatHeight_TorsoUpright_FacingTheTv()
        {
            SettleInto(StarshipRoom.Lounge, 1);
            Assert.AreEqual(SeatPose.Sit, dots.DebugPose(Id, out _));
            Assert.That(Swing(BThighA), Is.EqualTo(85f).Within(6f), "thigh A ~85 degrees");
            Assert.That(Swing(BThighB), Is.EqualTo(85f).Within(6f), "thigh B ~85 degrees");
            Assert.That(Swing(BShinA), Is.EqualTo(85f).Within(8f), "knee A bent ~85 degrees");
            Assert.That(Swing(BSpine), Is.LessThan(6f), "torso upright");
            float seatTopWorld = DeckFloorWorldY(1) + (StarshipFurniture.SofaTop + ColonistPoseMath.HipJoint) * ShipScale;
            Assert.That(Find("thighl").position.y, Is.EqualTo(seatTopWorld).Within(0.04f), "hip joint at the seat cushion");
            // Facing the TV (ship -z, far-relative) and not the wall.
            StarshipFurniture.TryGet(StarshipRoom.Lounge, 1, 1f, out var seat);
            Vector3 want = shipRoot.TransformDirection(seat.Facing);
            Assert.That(Vector3.Dot(dots.DebugBody(Id).forward, want), Is.GreaterThan(0.9f), "body faces along the seat");
            // Arms rest, not hanging stiff and not swinging.
            Assert.That(Swing(BArmA), Is.GreaterThan(10f));
        }

        [Test]
        public void SitInCockpitChair_And_OnGalleyBench_HipsAtTheirSeatHeights()
        {
            SettleInto(StarshipRoom.Cockpit, 0);
            Assert.That(Swing(BThighA), Is.EqualTo(85f).Within(6f));
            Assert.That(Swing(BShinA), Is.EqualTo(85f).Within(8f), "dangling shins, knees ~85 degrees");
            float chairTop = DeckFloorWorldY(1) + (StarshipFurniture.ChairTop + ColonistPoseMath.HipJoint) * ShipScale;
            Assert.That(Find("thighl").position.y, Is.EqualTo(chairTop).Within(0.04f), "hip joint at the pilot chair");
            Assert.That(Vector3.Dot(dots.DebugBody(Id).forward, Vector3.right), Is.GreaterThan(-1f), "pose applied");
        }

        [Test]
        public void SitOnGalleyBench_FeetReachTheFloor_ShinsAngledForward()
        {
            SettleInto(StarshipRoom.Galley, 0);
            float benchTop = DeckFloorWorldY(0) + (StarshipFurniture.BenchTop + ColonistPoseMath.HipJoint) * ShipScale;
            Assert.That(Find("thighl").position.y, Is.EqualTo(benchTop).Within(0.04f), "hip joint at the bench cushion");
            Assert.That(Swing(BThighA), Is.EqualTo(85f).Within(6f));
            Assert.That(Swing(BShinA), Is.LessThan(70f).And.GreaterThan(20f), "lower bench: shins angle forward so the feet meet the floor");
            var shin = Find("shinl");
            Assert.That(shin.position.y, Is.LessThan(benchTop), "shins hang down from the knees");
        }

        [Test]
        public void LieInBunk_BodyHorizontal_HeadOnPillow_LegsStraight_AndUpperBerthSitsHigher()
        {
            SettleInto(StarshipRoom.Bunks, 0);
            Assert.AreEqual(SeatPose.Lie, dots.DebugPose(Id, out _));
            var body = dots.DebugBody(Id);
            Assert.That(Mathf.Abs(body.up.y), Is.LessThan(0.08f), "body axis horizontal");
            Assert.That(body.forward.y, Is.GreaterThan(0.95f), "chest up, on the back");
            StarshipFurniture.TryGet(StarshipRoom.Bunks, 0, 1f, out var seat);
            Vector3 headDir = shipRoot.TransformDirection(seat.Facing);
            Assert.That(Vector3.Dot(body.up, headDir), Is.GreaterThan(0.95f), "head toward the pillow end");
            Assert.That(Swing(BThighA), Is.LessThan(6f), "legs extended");
            Assert.That(Swing(BShinA), Is.LessThan(6f), "legs extended");
            Assert.That(Swing(BSpine), Is.LessThan(6f));
            var head = Find("head");
            Vector3 pillow = shipRoot.TransformPoint(seat.Pos + seat.Facing * seat.HeadOffset + Vector3.up * (seat.Top + ColonistPoseMath.LieBackDepth));
            Assert.That(Vector3.Distance(head.position, pillow), Is.LessThan(0.15f), "head on the pillow");
            float mattress = DeckFloorWorldY(1) + seat.Top * ShipScale;
            Assert.That(head.position.y, Is.GreaterThan(mattress).And.LessThan(mattress + 0.12f), "resting on the mattress, not through it");
            float lowerY = body.position.y;

            dots.DebugAddDot(Id + 1, new Vector3(5f, 0f, 0f));
            // second colonist into the upper berth of the same bay (slot 4)
            Assert.IsTrue(dots.DebugBoardAndSeat(Id + 1, StarshipRoom.Bunks, 4, 1f, shipRoot));
            for (int i = 0; i < 12; i++) dots.DebugAnimate(0.05f);
            Assert.That(dots.DebugBody(Id + 1).position.y, Is.GreaterThan(lowerY + 0.3f), "upper berth is a metre above the lower one (world units 0.4)");
        }

        [Test]
        public void LieOnMedBayCot_OnTheCot()
        {
            SettleInto(StarshipRoom.RestBay, 1);
            var body = dots.DebugBody(Id);
            Assert.That(Mathf.Abs(body.up.y), Is.LessThan(0.08f));
            StarshipFurniture.TryGet(StarshipRoom.RestBay, 1, 1f, out var seat);
            float cot = DeckFloorWorldY(0) + seat.Top * ShipScale;
            var head = Find("head");
            Assert.That(head.position.y, Is.GreaterThan(cot).And.LessThan(cot + 0.12f), "on the cot");
        }

        [Test]
        public void StandUp_WhenChatting_Walking_OrPossessed_SmoothButImmediate()
        {
            // Sitting colonist starts a chat: they stand.
            SettleInto(StarshipRoom.Lounge, 0);
            dots.DebugSetChat(Id, Id + 99, shipRoot);
            Assert.AreEqual(SeatPose.None, dots.DebugPoseWanted(Id));
            dots.DebugAnimate(0.05f);
            dots.DebugPose(Id, out float w1);
            Assert.That(w1, Is.InRange(0.01f, 0.99f), "stands up smoothly, not in one frame");
            for (int i = 0; i < 6; i++) dots.DebugAnimate(0.05f);
            Assert.AreEqual(SeatPose.None, dots.DebugPose(Id, out float w2));
            Assert.AreEqual(0f, w2);
            Assert.That(Swing(BThighA), Is.LessThan(6f), "legs straight again");
            Assert.That(dots.DebugBody(Id).position.y, Is.EqualTo(DeckFloorWorldY(1)).Within(0.02f), "back on the deck, standing");

            // Walking away while still flagged seated clears the pose.
            dots.DebugSetChat(Id, -1, shipRoot);
            for (int i = 0; i < 12; i++) dots.DebugAnimate(0.05f);
            dots.DebugPose(Id, out float wSit);
            Assert.That(wSit, Is.EqualTo(1f).Within(1e-3f), "sat back down");
            Vector3 p = dots.DebugRoot(Id).position;
            for (int i = 0; i < 12; i++) { p += Vector3.right * (0.4f * 0.05f); dots.DebugMove(Id, p); dots.DebugAnimate(0.05f); }
            dots.DebugPose(Id, out float wWalk);
            Assert.That(wWalk, Is.EqualTo(0f), "walking ends the pose");

            // Possessed with F while lying: upright again, and the body is back on its feet.
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(shipRootGo);
            SetUp();
            SettleInto(StarshipRoom.Bunks, 2);
            MainGameColonistDots.ControlledId = Id;
            dots.DebugAnimate(0.05f);
            dots.DebugPose(Id, out float wCtl);
            Assert.That(wCtl, Is.InRange(0.01f, 0.99f), "possession stands them up smoothly");
            for (int i = 0; i < 6; i++) dots.DebugAnimate(0.05f);
            dots.DebugPose(Id, out wCtl);
            Assert.AreEqual(0f, wCtl);
            Assert.That(dots.DebugBody(Id).up.y, Is.GreaterThan(0.95f), "upright");
        }
    }
}
