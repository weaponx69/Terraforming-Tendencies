using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>How a colonist uses a piece of Starship furniture.</summary>
    public enum SeatPose { None, Sit, Lie }

    /// <summary>
    /// One place to sit or lie on the Starship's 3D decks (PK 42D v3, Brian t550u-t552u: "they never lay down or sit down").
    /// Positions are ship metres, z already multiplied by the cutaway side <c>far</c>. <see cref="Pos"/> is the floor
    /// point under the hips (sit) or under the mattress centre (lie); <see cref="Top"/> is the height of the cushion or
    /// mattress above the deck; <see cref="Facing"/> is the way the chest faces (sit) or the head points (lie).
    /// </summary>
    public readonly struct StarshipSeat
    {
        public readonly StarshipRoom Room;
        public readonly int Index;
        public readonly SeatPose Pose;
        public readonly string Furniture;
        public readonly Vector3 Pos;
        public readonly float Top;
        public readonly Vector3 Facing;
        public readonly float HeadOffset;   // lie: head centre this far from Pos along Facing
        public readonly float ArmPitch, ForePitch; // sit: where the hands rest

        public StarshipSeat(StarshipRoom room, int index, SeatPose pose, string furniture, Vector3 pos, float top, Vector3 facing, float headOffset, float armPitch, float forePitch)
        {
            Room = room; Index = index; Pose = pose; Furniture = furniture; Pos = pos; Top = top; Facing = facing;
            HeadOffset = headOffset; ArmPitch = armPitch; ForePitch = forePitch;
        }
    }

    /// <summary>
    /// The seat and bed layout of the Starship habitat. Slot n of a room is seat n here, so everyone aboard who picks the
    /// same room gets their own place (a slot past the last seat just stands, as before). Shared with the cutaway builder so
    /// the cushions drawn and the places used cannot drift apart. Pure data, no scene needed.
    /// </summary>
    public static class StarshipFurniture
    {
        public const float SofaTop = 0.44f, BenchTop = 0.29f, ChairTop = 0.58f, CotTop = 0.67f;
        public const float LoungeSofaX = 1f, LoungeNookX = -7f;
        /// <summary>HGW-184: the near-side sofa (first person) sits further aft, facing its own TV across the centre aisle.</summary>
        public const float LoungeNearSofaX = -2.4f;
        public const float GalleyBenchFarZ = 1.3f, GalleyBenchNearZ = -0.6f;
        public const float ChairX = 7.65f, ChairSpacing = 1.05f;
        public const int BunkBays = 4, BunkLevels = 2;

        /// <summary>Where the colony TV stands in the Lounge (ship metres, z far-relative); the sofa faces it.</summary>
        public static readonly Vector3 TvSpot = new Vector3(LoungeSofaX, 0f, -0.6f);

        public static int SeatCount(StarshipRoom r)
        {
            switch (r)
            {
                case StarshipRoom.Lounge: return 4;     // 4 on the sofa (Brian t811u: the reading-nook couch by the stair is gone)
                case StarshipRoom.Galley: return 6;     // 3 on each bench
                case StarshipRoom.Cockpit: return 3;    // pilot chairs
                case StarshipRoom.Bunks: return BunkBays * BunkLevels + HoldBerthBays.Length * MainGameData.CrewQuartersBunksPerBay; // fitted hold bunks first, then the 8 deck berths
                case StarshipRoom.RestBay: return 2;    // Med Bay cots
                default: return 0;
            }
        }

        /// <summary>The bunk bay's x (ship metres) for berth <paramref name="i"/>, and the berth's height above the deck.</summary>
        /// <summary>Brian t640u: fitted Crew Quarters bays in the hold (x order) whose bunks the crew now sleep in. Visual only.</summary>
        public static int[] HoldBerthBays = new int[0];
        public static int HoldVersion;

        public static void SetHoldQuarters(MainGameColony colony)
        {
            var list = new List<int>();
            if (colony != null)
                foreach (var hz in StarshipBayMap3D.Zones)
                    if (hz.Level == StarshipBayMap3D.HoldLevel && StarshipBayModules3D.StageOf(colony, hz.Bay, out _) == StarshipModuleStage.Quarters) list.Add(hz.Bay);
            list.Sort((a, b) => StarshipBayMap3D.Zones[a].X0.CompareTo(StarshipBayMap3D.Zones[b].X0));
            bool same = list.Count == HoldBerthBays.Length;
            for (int i = 0; same && i < list.Count; i++) same = list[i] == HoldBerthBays[i];
            if (same) return;
            HoldBerthBays = list.ToArray();
            HoldVersion++;
        }

        public static void BerthXY(int i, out float x, out float rise)
        {
            int bay = i % BunkBays, lv = i / BunkBays;
            x = StarshipInteriorDeck.Spec(StarshipRoom.Bunks).X0 + 1.3f + bay * 2.15f;
            rise = 0.3f + lv * 1.0f;
        }

        /// <summary>Far-relative z of a berth following the curved wall (shared with the cutaway builder).</summary>
        public static float BerthZ(float x, float deckY, float berthY) =>
            Mathf.Min(StarshipInteriorDeck.WidthAt(x, deckY + 0.5f), StarshipInteriorDeck.WidthAt(x, berthY + 0.5f)) - 0.55f;

        public static bool TryGet(StarshipRoom room, int index, float far, out StarshipSeat seat)
        {
            seat = default;
            if (index < 0 || index >= SeatCount(room)) return false;
            int deck = StarshipInteriorDeck.DeckOf(room);
            float y = StarshipInteriorDeck.DeckY(deck);
            float hw = StarshipInteriorDeck.RoomHalfWidth(room);
            Vector3 toRoom = new Vector3(0f, 0f, -far);   // chest toward the open side / room centre
            Vector3 toWall = new Vector3(0f, 0f, far);
            switch (room)
            {
                case StarshipRoom.Lounge:
                {
                    float x = index < 4 ? LoungeSofaX + (index - 1.5f) : LoungeNookX + (index == 4 ? -0.6f : 0.6f);
                    seat = new StarshipSeat(room, index, SeatPose.Sit, index < 4 ? "Lounge sofa" : "Reading nook", new Vector3(x, y, (hw - 0.62f) * far), SofaTop, toRoom, 0f, -0.35f, -1.1f);
                    return true;
                }
                case StarshipRoom.Galley:
                {
                    float cx = StarshipInteriorDeck.RoomCenterX(StarshipRoom.Galley);
                    bool farBench = index % 2 == 0;
                    float x = cx + (index / 2 - 1) * 1.0f;
                    seat = new StarshipSeat(room, index, SeatPose.Sit, "Galley bench", new Vector3(x, y, (farBench ? GalleyBenchFarZ : GalleyBenchNearZ) * far), BenchTop + 0.34f, // HGW-419: sit higher so torsos clear the mess table
                        farBench ? toRoom : toWall, 0f, -0.45f, -1.2f);
                    return true;
                }
                case StarshipRoom.Cockpit:
                {
                    float sz = index == 0 ? 0f : (index == 1 ? -ChairSpacing : ChairSpacing);
                    seat = new StarshipSeat(room, index, SeatPose.Sit, "Pilot chair", new Vector3(ChairX, y, sz * far), ChairTop, Vector3.right, 0f, -0.8f, -0.5f);
                    return true;
                }
                case StarshipRoom.Bunks:
                {
                    int holdBerths = HoldBerthBays.Length * MainGameData.CrewQuartersBunksPerBay;
                    if (index < holdBerths)
                    {
                        // Fitted hold bunks fill first (the ones the player paid for): down the hatch ladder, head on the pillow at the near end.
                        int k = index, n = MainGameData.CrewQuartersBunksPerBay;
                        var hz = StarshipBayMap3D.Zones[HoldBerthBays[k / n]];
                        Vector3 hb = StarshipBayModules3D.Berth(hz, k % n, out float htop);
                        seat = new StarshipSeat(room, index, SeatPose.Lie, "Hold bunk", new Vector3(hb.x, hb.y, hb.z * far), htop, new Vector3(0f, 0f, -far), 0.75f, 0f, 0f);
                        return true;
                    }
                    BerthXY(index - holdBerths, out float bx, out float rise);
                    float zz = BerthZ(bx, y, y + rise);
                    seat = new StarshipSeat(room, index, SeatPose.Lie, "Crew bunk", new Vector3(bx, y, zz * far), rise + 0.2f, Vector3.left, 0.75f, 0f, 0f);
                    return true;
                }
                case StarshipRoom.RestBay:
                {
                    float bx = StarshipInteriorDeck.Spec(StarshipRoom.RestBay).X0 + 1.3f + index * 2.2f;
                    seat = new StarshipSeat(room, index, SeatPose.Lie, "Med Bay cot", new Vector3(bx, y, (hw - 0.55f) * far), CotTop, Vector3.left, 0.7f, 0f, 0f);
                    return true;
                }
            }
            return false;
        }

        /// <summary>The spot to walk to for slot <paramref name="slot"/>: its seat or bed when the room has one, else the old standing spot.</summary>
        public static Vector3 Target(StarshipRoom room, int slot, float far, out bool hasSeat, out StarshipSeat seat)
        {
            hasSeat = TryGet(room, slot, far, out seat);
            return hasSeat ? seat.Pos : StarshipInteriorDeck.Slot(room, slot, far);
        }
    }

    /// <summary>
    /// Bone angles (radians, in the dot rig's own convention: pitch is positive when the tip of a hanging limb swings
    /// back, so a forward swing is negative) for the sit and lie-down poses, from the seat's height. Pure maths.
    /// </summary>
    public static class ColonistPoseMath
    {
        /// <summary>Model metres (the 1.8 m suit model); the dots draw it 1 : 1 with ship metres.</summary>
        public const float LegThigh = 0.42f, LegShin = 0.50f;
        public const float HipJoint = 0.10f;            // hip joint above the cushion
        public const float SitThigh = 85f * Mathf.Deg2Rad;
        public const float LieBackDepth = 0.13f;        // body axis above the mattress when on the back
        public const float HeadToFeet = 1.65f;          // head centre to the soles, along the body

        public struct Pose
        {
            public float Thigh, Shin;   // absolute pitch of the thigh and of the shin (shin local = Shin - Thigh)
            public float Lean, Head, Arm, Fore;
            public float BodyOff;       // root height above the standing root (model metres)
        }

        public static Pose Sit(in StarshipSeat s)
        {
            float hip = s.Top + HipJoint;
            float drop = hip - LegThigh * Mathf.Cos(SitThigh);
            float shin = drop >= LegShin ? 0f : -Mathf.Acos(Mathf.Clamp01(drop / LegShin)); // low seats: feet planted ahead, shins angled
            return new Pose { Thigh = -SitThigh, Shin = shin, Lean = 0.03f, Head = 0f, Arm = s.ArmPitch, Fore = s.ForePitch, BodyOff = hip - (LegThigh + LegShin) };
        }

        public static Pose Lie(in StarshipSeat s) =>
            new Pose { Thigh = 0.03f, Shin = 0.05f, Lean = 0f, Head = 0f, Arm = 0.08f, Fore = -0.25f, BodyOff = 0f };

        /// <summary>Ship-metre point where the lying body's root (the soles) goes, so the head rests on the pillow.</summary>
        public static Vector3 LieOrigin(in StarshipSeat s) =>
            s.Pos + Vector3.up * (s.Top + LieBackDepth) - s.Facing * (HeadToFeet - s.HeadOffset);

        /// <summary>Is the shin's knee bend, in degrees, for a sit pose (thigh to shin).</summary>
        public static float KneeBendDegrees(in Pose p) => (p.Shin - p.Thigh) * Mathf.Rad2Deg;
    }
}
