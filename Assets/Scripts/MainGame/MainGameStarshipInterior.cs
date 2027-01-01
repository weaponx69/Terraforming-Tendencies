using System.Collections.Generic;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Rendering;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>PK 42D: rooms of the Starship crew habitat (two decks plus the nosecone flight deck).</summary>
    public enum StarshipRoom { Airlock, Galley, Lounge, Bunks, RestBay, Hydroponics, Cockpit, StairHall }

    /// <summary>
    /// PK 42D v2 (Brian t548u: "Where's the cockpit? They wouldn't wear spacesuits inside."): pure layout of a
    /// two-deck horizontal Starship habitat in ship metres (x along the hull, 0 = the airlock; y up from the ground
    /// under the hull; z across, times <c>far</c> so +z is always the wall away from the camera).
    /// Lower deck: Hydroponics, Rest/Med Bay, Stair Hall, Airlock Vestibule, Galley & Mess.
    /// Upper deck: Crew Deck bunks, Lounge, and the Flight Deck up in the nosecone. A ramp stair joins the decks.
    /// </summary>
    public static class StarshipInteriorDeck
    {
        // Brian t640u/t641u: the lower deck floor sits 0.45 m higher (decks were tall) so the under-deck hold has room for upright bunk racks.
        // Brian (2026-12-15, "make the floors even"): the hold, the lower deck and the upper deck are three equal spaces, each one DeckPitch
        // tall, filling the hull from the hold floor (AxisY - 3.85, unchanged) up to the hull top (AxisY + Radius).
        public const float DeckPitch = (StarshipCommandPostMesh.Radius + 3.85f) / 3f;   // 2.783 m
        public const float LowerY = StarshipCommandPostMesh.AxisY - 3.85f + DeckPitch;   // 3.453 m
        public const float UpperY = LowerY + DeckPitch;                                  // 6.237 m
        public const float DeckGap = UpperY - LowerY;
        public const float HeadClear = 1.85f;
        public const float WallInset = 0.45f;
        public const float BulkheadHalf = 0.12f;
        public const float BulkheadNearZ = -0.9f;   // bulkhead walls stop here; nearer is the doorway / corridor
        // HGW-184 (Brian t813u: "The designers wouldn't just put everything on the left side of the ship"): rooms on both sides,
        // so the corridor runs down the middle of each deck through a centre doorway in every bulkhead.
        public const float CorridorZ = 0f;
        /// <summary>HGW-184: half width of the centre doorway; bulkheads run from here out to the hull (far side always, near side in first person).</summary>
        public const float DoorHalf = 0.9f;
        /// <summary>Where crew step in from the airlock's inner hatch (near side of the vestibule).</summary>
        public const float HatchEntryZ = -1.9f;
        /// <summary>HGW-184: true while the near-side rooms and bulkheads are built (first person / Enclosed); the cutaway leaves the near side open.</summary>
        public static bool NearSideWalls;
        public const float BodyRadius = 0.3f;
        public const int SlotsPerRoom = 6;
        public const float AftX = -21f;            // aft pressure bulkhead (propellant tank dome behind it)
        public const float LowerEndX = 9.5f;
        public const float UpperEndX = 9.6f;       // flight deck: the nosecone narrows, so with the higher upper deck it stops where there is still head room
        // Stair ramp (far half): bottom on the lower deck, top on the upper deck.
        public const float RampTopX = -9.2f, RampBottomX = -4.2f, BandLo = 0.5f, BandHi = 1.7f;
        // Brian t640u / HGW-191: wide floor hatch in the Stair Hall (clear of the -3.0 bulkhead) with a sturdy ship ladder down into the hold.
        public const float HatchX = -4.15f, HatchX0 = -4.90f, HatchX1 = -3.40f, HatchZ0 = 1.85f, HatchZ1 = 3.15f;
        public const float HatchEdgeZ = 1.45f, HoldLadderTopZ = 2.55f, HoldLadderFootZ = 1.15f, HoldAisleZ = 0.75f;
        static bool InHold(Vector3 m) => m.y < LowerY - 0.5f;

        // Brian t811u / HGW-191: the walking player (F) can climb the hatch ladder down into the hold (sleeping and storage) and back up.
        /// <summary>Far-relative z on the ladder at height y: top (lower deck) at HoldLadderTopZ, foot (hold) at HoldLadderFootZ.</summary>
        static float LadderZ(float y)
        {
            float hy = StarshipBayMap3D.HoldFloorY;
            return Mathf.Lerp(HoldLadderFootZ, HoldLadderTopZ, Mathf.InverseLerp(hy, LowerY, y));
        }

        static float LadderY(float zf)
        {
            float hy = StarshipBayMap3D.HoldFloorY;
            return Mathf.Lerp(hy, LowerY, Mathf.InverseLerp(HoldLadderFootZ, HoldLadderTopZ, zf));
        }

        /// <summary>Between the hold floor and the lower deck, at the hatch ladder.</summary>
        public static bool OnLadder(Vector3 m, float far)
        {
            if (m.y <= StarshipBayMap3D.HoldFloorY + 0.05f || m.y >= LowerY - 0.05f) return false;
            float zf = m.z * far;
            return Mathf.Abs(m.x - HatchX) < 1.1f && zf > HoldLadderFootZ - 0.5f && zf < HoldLadderTopZ + 0.5f;
        }

        static bool AtHatchX(float x) => x >= HatchX0 - 0.35f && x <= HatchX1 + 0.35f;

        /// <summary>Step along the ladder: z sets the height; past the top = lower deck in front of the hatch, past the foot = hold aisle.</summary>
        static Vector3 LadderStep(float zf, float far)
        {
            if (zf >= HoldLadderTopZ) return new Vector3(HatchX, LowerY, HatchEdgeZ * far);
            if (zf <= HoldLadderFootZ) return new Vector3(HatchX, StarshipBayMap3D.HoldFloorY, HoldAisleZ * far);
            return new Vector3(HatchX, LadderY(zf), zf * far);
        }

        public struct RoomSpec { public StarshipRoom Room; public int Deck; public float X0, X1; }

        static RoomSpec R(StarshipRoom r, int d, float a, float b) => new RoomSpec { Room = r, Deck = d, X0 = a, X1 = b };

        public static readonly RoomSpec[] Rooms =
        {
            R(StarshipRoom.Hydroponics, 0, -21f, -15f), R(StarshipRoom.RestBay, 0, -15f, -10f), R(StarshipRoom.StairHall, 0, -10f, -3f),
            R(StarshipRoom.Airlock, 0, -3f, 3f), R(StarshipRoom.Galley, 0, 3f, LowerEndX),
            R(StarshipRoom.Bunks, 1, -21f, -11.5f), R(StarshipRoom.Lounge, 1, -11.5f, 5f), R(StarshipRoom.Cockpit, 1, 5f, UpperEndX),
        };
        static readonly float[] LowerBulkheads = { -15f, -10f, -3f, 3f };
        static readonly float[] UpperBulkheads = { -11.5f, 5f };

        public static float DeckY(int deck) => deck == 0 ? LowerY : UpperY;
        public static float[] Bulkheads(int deck) => deck == 0 ? LowerBulkheads : UpperBulkheads;
        public static float DeckXMax(int deck) => deck == 0 ? LowerEndX : UpperEndX;

        public static RoomSpec Spec(StarshipRoom r)
        {
            for (int i = 0; i < Rooms.Length; i++) if (Rooms[i].Room == r) return Rooms[i];
            return Rooms[0];
        }
        public static int Index(StarshipRoom r) { for (int i = 0; i < Rooms.Length; i++) if (Rooms[i].Room == r) return i; return -1; }
        public static int DeckOf(StarshipRoom r) => Spec(r).Deck;
        public static void RoomX(StarshipRoom r, out float x0, out float x1) { var s = Spec(r); x0 = s.X0; x1 = s.X1; }
        public static float RoomCenterX(StarshipRoom r) { var s = Spec(r); return (s.X0 + s.X1) * 0.5f; }

        /// <summary>Half the hull width at x and height y (inside the wall lining).</summary>
        public static float WidthAt(float x, float y)
        {
            float rad = StarshipCommandPostMesh.RadiusAt(x) - WallInset;
            float dy = y - StarshipCommandPostMesh.AxisY;
            return rad > Mathf.Abs(dy) ? Mathf.Sqrt(rad * rad - dy * dy) : 0f;
        }

        /// <summary>Walkable half width on a deck: room for the feet and for the head.</summary>
        public static float HalfWidthAt(float x, int deck)
        {
            float y = DeckY(deck);
            return Mathf.Min(WidthAt(x, y + 0.05f), WidthAt(x, y + HeadClear));
        }

        public static float RoomHalfWidth(StarshipRoom r)
        {
            var s = Spec(r);
            return Mathf.Min(HalfWidthAt(s.X0 + 0.2f, s.Deck), HalfWidthAt(Mathf.Min(s.X1, s.X0 + 6f) - 0.2f, s.Deck));
        }

        public static int DeckAtY(float y) => y < (LowerY + UpperY) * 0.5f ? 0 : 1;

        public static StarshipRoom RoomAt(Vector3 m)
        {
            int deck = DeckAtY(m.y);
            StarshipRoom last = StarshipRoom.Airlock;
            for (int i = 0; i < Rooms.Length; i++)
            {
                if (Rooms[i].Deck != deck) continue;
                last = Rooms[i].Room;
                if (m.x < Rooms[i].X1) return Rooms[i].Room;
            }
            return last;
        }

        /// <summary>Where the 42C brain sends someone aboard; some Lounge-goers stand watch on the flight deck.</summary>
        public static StarshipRoom RoomFor(ColonistAboardSpot spot, int colonistId)
        {
            switch (spot)
            {
                case ColonistAboardSpot.Galley: return StarshipRoom.Galley;
                case ColonistAboardSpot.RestBay: return StarshipRoom.RestBay;
                case ColonistAboardSpot.Bunks: return StarshipRoom.Bunks;
                default: return Mathf.Abs(colonistId) % 3 == 0 ? StarshipRoom.Cockpit : StarshipRoom.Lounge;
            }
        }

        /// <summary>
        /// Visual home on the decks. Needs still win (galley, rest bay, bunks, flight watch).
        /// Healthy lounge crew otherwise leave the lower deck empty: growers stand by the racks,
        /// and one of every three sits in the mess.
        /// </summary>
        public static StarshipRoom LivingRoom(ColonistAboardSpot spot, int colonistId, bool grower)
        {
            var room = RoomFor(spot, colonistId);
            if (room != StarshipRoom.Lounge) return room;
            if (grower) return StarshipRoom.Hydroponics;
            if (Mathf.Abs(colonistId) % 3 == 1) return StarshipRoom.Galley;
            return room;
        }

        public static bool InsideHull(Vector3 m)
        {
            if (m.x <= StarshipCommandPostMesh.AftX || m.x >= StarshipCommandPostMesh.TipX) return false;
            float r = StarshipCommandPostMesh.RadiusAt(m.x);
            float dy = m.y - StarshipCommandPostMesh.AxisY;
            return dy * dy + m.z * m.z < r * r;
        }

        public static float RampY(float x) => Mathf.Lerp(UpperY, LowerY, Mathf.InverseLerp(RampTopX, RampBottomX, x));
        static bool InBand(float zf) => zf >= BandLo - 0.05f && zf <= BandHi + 0.05f;
        static bool InRampX(float x) => x > RampTopX && x < RampBottomX;

        /// <summary>0 lower deck, 1 upper deck, 2 on the stair ramp.</summary>
        public static int Level(Vector3 m)
        {
            if (Mathf.Abs(m.y - LowerY) < 0.02f) return 0;
            if (Mathf.Abs(m.y - UpperY) < 0.02f) return 1;
            return 2;
        }

        public static Vector3 Entry(float far) => new Vector3(0f, LowerY, HatchEntryZ * far);

        public static Vector3 Slot(StarshipRoom r, int slot, float far)
        {
            var s = Spec(r);
            float y = DeckY(s.Deck);
            int k = Mathf.Max(0, slot) % SlotsPerRoom, lap = Mathf.Max(0, slot) / SlotsPerRoom;
            float x, z;
            if (r == StarshipRoom.RestBay && slot >= 2)
            {
                // Item 59: quarantine overflow floor spots for sick crew past the 2 Med Bay cots, on the open side of the
                // room (the cots sit against the far wall): 4 spots per row, 0.95 m apart, rows 0.85 m apart, all inside
                // x -15..-10 and clear of the cots, so extra sick crew never stack on one point.
                int j = slot - 2;
                float rx = (j % 4) * 0.95f, rz = (j / 4) * 0.85f;
                var q = new Vector3(s.X0 + 0.75f + rx, y, (-0.75f + rz) * far);
                return Clamp(q, q, far);
            }
            if (r == StarshipRoom.Cockpit)
            {
                x = k < 3 ? 6.9f : 6.0f;
                z = (k % 3 - 1) * (k < 3 ? 1.05f : 1.3f);
            }
            else
            {
                float cx = (s.X0 + s.X1) * 0.5f;
                if (r == StarshipRoom.Lounge) cx = StarshipFurniture.LoungeSofaX;            // the seating end, clear of the stair well
                if (r == StarshipRoom.StairHall) cx = -6.6f;
                float half = Mathf.Min(1.5f, (s.X1 - s.X0) * 0.5f - 0.7f);
                x = cx + (k % 3 - 1) * half;
                z = k < 3 ? 0.95f : -0.3f;
                if (r == StarshipRoom.StairHall) z = k < 3 ? -0.2f : -1.2f;
            }
            x += lap * 0.35f;
            var p = new Vector3(x, y, z * far);
            return Clamp(p, p, far);
        }

        public static Vector3 FacePoint(StarshipRoom r, float far)
        {
            var s = Spec(r);
            if (r == StarshipRoom.Cockpit) return new Vector3(16f, UpperY, 0f);
            return new Vector3(r == StarshipRoom.Lounge ? StarshipFurniture.LoungeSofaX : (s.X0 + s.X1) * 0.5f, DeckY(s.Deck), 0.35f * far);
        }

        /// <summary>Snap any point onto the walkable decks or the stair (nearest level).</summary>
        public static Vector3 Clamp(Vector3 m, float far)
        {
            float zf = m.z * far;
            if (OnLadder(m, far)) return new Vector3(HatchX, m.y, LadderZ(m.y) * far);
            if (InHold(m)) return HoldClamp(m.x, zf, far); // the under-deck hold keeps its own floor (it used to snap up to the lower deck)
            Vector3 s;
            if (InRampX(m.x) && InBand(zf) && m.y > LowerY + 0.05f && m.y < UpperY - 0.05f) s = new Vector3(m.x, RampY(m.x), m.z);
            else s = new Vector3(m.x, DeckAtY(m.y) == 0 ? LowerY : UpperY, m.z);
            return Clamp(s, s, far);
        }

        /// <summary>One walking step from <paramref name="from"/> toward <paramref name="to"/>, kept on decks, stair, hull and doorways.</summary>
        public static Vector3 Clamp(Vector3 from, Vector3 to, float far)
        {
            if (OnLadder(from, far))
            {
                // HGW-191: climb or descend smoothly along the ladder without freezing on sideways drift.
                float dz = (to.z - from.z) * far;
                return LadderStep(from.z * far + dz, far);
            }
            if (InHold(from))
            {
                float zf0 = from.z * far, zfh = to.z * far;
                // HGW-191: at the foot of the ladder, walking toward the ladder climbs up cleanly onto the rungs.
                if ((AtHatchX(from.x) || AtHatchX(to.x)) && Mathf.Abs(to.x - HatchX) <= 1.15f
                    && zfh > zf0 && zfh >= HoldLadderFootZ - 0.15f)
                    return LadderStep(Mathf.Max(zfh, HoldLadderFootZ + 0.12f), far);
                return HoldClamp(to.x, zfh, far);
            }
            int lvl = Level(from);
            if (lvl == 2 && !(InRampX(from.x) || Mathf.Approximately(from.x, RampTopX) || Mathf.Approximately(from.x, RampBottomX)))
                lvl = DeckAtY(from.y);
            float x = to.x, z = to.z * far, z0 = from.z * far;
            if (lvl == 2)
            {
                z = Mathf.Clamp(z, BandLo + 0.1f, BandHi - 0.1f); // stair rails
                if (x <= RampTopX) lvl = 1;
                else if (x >= RampBottomX) lvl = 0;
                else return new Vector3(x, RampY(x), z * far);
            }
            else if (InRampX(x) && z > BandLo - BodyRadius && z < BandHi + BodyRadius)
            {
                bool endEntry = InBand(z0) && InBand(z) && (lvl == 0 ? from.x >= RampBottomX - 0.3f : from.x <= RampTopX + 0.3f);
                if (endEntry)
                {
                    z = Mathf.Clamp(z, BandLo + 0.1f, BandHi - 0.1f);
                    return new Vector3(x, RampY(x), z * far);
                }
                if (InRampX(from.x))
                    z = z0 < (BandLo + BandHi) * 0.5f ? Mathf.Min(z, BandLo - BodyRadius) : Mathf.Max(z, BandHi + BodyRadius);
                else x = from.x <= RampTopX ? Mathf.Min(x, RampTopX) : Mathf.Max(x, RampBottomX);
            }
            // HGW-191: lower deck: walking into the floor hatch from any angle steps cleanly onto the ladder going down.
            if (lvl == 0 && AtHatchX(x) && z >= HatchZ0 && z <= HatchZ1 + 0.15f)
                return LadderStep(HoldLadderTopZ - 0.18f, far);
            return DeckClamp(x, z, lvl, from.x, far);
        }

        /// <summary>Hold floor: the under-deck hold runs from the aft bulkhead to HoldEndX, as wide as the hull allows at head height.</summary>
        const float HoldEndX = 9f;
        static Vector3 HoldClamp(float x, float zf, float far)
        {
            x = Mathf.Clamp(x, AftX + 0.15f + BodyRadius, HoldEndX - 0.15f - BodyRadius);
            float hw = Mathf.Max(0.4f, Mathf.Min(StarshipBayMap3D.HalfWidth(StarshipBayMap3D.HoldLevel, x - BodyRadius), StarshipBayMap3D.HalfWidth(StarshipBayMap3D.HoldLevel, x + BodyRadius)) - BodyRadius);
            zf = Mathf.Clamp(zf, -hw, hw);
            return new Vector3(x, StarshipBayMap3D.HoldFloorY, zf * far);
        }

        static Vector3 DeckClamp(float x, float zf, int deck, float fromX, float far)
        {
            x = Mathf.Clamp(x, AftX + 0.15f + BodyRadius, DeckXMax(deck) - (deck == 0 ? 0.15f + BodyRadius : 0f));
            float hw = Mathf.Max(0.4f, Mathf.Min(HalfWidthAt(x - BodyRadius, deck), HalfWidthAt(x + BodyRadius, deck)) - BodyRadius);
            if (deck == 1)
                while (hw <= 0.41f && x > 5f) { x -= 0.05f; hw = Mathf.Min(HalfWidthAt(x - BodyRadius, 1), HalfWidthAt(x + BodyRadius, 1)) - BodyRadius; }
            hw = Mathf.Max(0.4f, hw);
            zf = Mathf.Clamp(zf, -hw, hw);
            if (zf > DoorHalf - BodyRadius || (NearSideWalls && zf < -(DoorHalf - BodyRadius))) // HGW-184: centre doorways, walls both sides
            {
                var bs = Bulkheads(deck);
                for (int i = 0; i < bs.Length; i++)
                {
                    float b = bs[i], reach = BulkheadHalf + BodyRadius;
                    if (Mathf.Abs(x - b) < reach || (fromX < b) != (x < b)) x = fromX < b ? b - reach : b + reach; // no tunnelling through a wall
                }
            }
            return new Vector3(x, DeckY(deck), zf * far);
        }

        /// <summary>Indoor route: within a room straight; else via the corridor; between decks via the stair.</summary>
        public static void PathTo(Vector3 from, Vector3 to, float far, List<Vector3> path)
        {
            bool fromHold = InHold(from), toHold = InHold(to);
            if (fromHold || toHold)
            {
                // Hold bunks: along the far-side aisle, up or down the hatch ladder, then the normal deck route.
                float hy = StarshipBayMap3D.HoldFloorY;
                var edge = new Vector3(HatchX, LowerY, HatchEdgeZ * far);
                var top = new Vector3(HatchX, LowerY, HoldLadderTopZ * far);
                var foot = new Vector3(HatchX, hy, HoldLadderFootZ * far);
                var aisle = new Vector3(HatchX, hy, HoldAisleZ * far);
                if (fromHold && toHold)
                {
                    path.Clear();
                    path.Add(new Vector3(from.x, hy, HoldAisleZ * far));
                    path.Add(new Vector3(to.x, hy, HoldAisleZ * far));
                    path.Add(to);
                    return;
                }
                if (toHold)
                {
                    PathTo(from, edge, far, path);
                    path.Add(top); path.Add(foot); path.Add(aisle);
                    path.Add(new Vector3(to.x, hy, HoldAisleZ * far));
                    path.Add(to);
                    return;
                }
                var rest = new List<Vector3>();
                PathTo(edge, to, far, rest);
                path.Clear();
                path.Add(new Vector3(from.x, hy, HoldAisleZ * far));
                path.Add(aisle); path.Add(foot); path.Add(top); path.Add(edge);
                path.AddRange(rest);
                return;
            }
            path.Clear();
            int d0 = Level(from), d1 = DeckAtY(to.y);
            if (d0 == 2) d0 = DeckAtY(from.y);
            float mid = (BandLo + BandHi) * 0.5f * far;
            if (d0 == d1)
            {
                if (RoomAt(from) != RoomAt(to))
                {
                    float y = DeckY(d0);
                    path.Add(new Vector3(from.x, y, CorridorZ * far));
                    path.Add(new Vector3(to.x, y, CorridorZ * far));
                }
                path.Add(to);
                return;
            }
            float yL = LowerY, yU = UpperY;
            float lowFoot = RampBottomX + 0.45f, upFoot = RampTopX - 0.6f;
            if (d0 == 0)
            {
                path.Add(new Vector3(from.x, yL, CorridorZ * far));
                path.Add(new Vector3(lowFoot, yL, CorridorZ * far));
                path.Add(new Vector3(lowFoot, yL, mid));
                path.Add(new Vector3(RampBottomX, yL, mid));
                path.Add(new Vector3(RampTopX, yU, mid));
                path.Add(new Vector3(upFoot, yU, mid));
                path.Add(new Vector3(upFoot, yU, CorridorZ * far));
                path.Add(new Vector3(to.x, yU, CorridorZ * far));
            }
            else
            {
                path.Add(new Vector3(from.x, yU, CorridorZ * far));
                path.Add(new Vector3(upFoot, yU, CorridorZ * far));
                path.Add(new Vector3(upFoot, yU, mid));
                path.Add(new Vector3(RampTopX, yU, mid));
                path.Add(new Vector3(RampBottomX, yL, mid));
                path.Add(new Vector3(lowFoot, yL, mid));
                path.Add(new Vector3(lowFoot, yL, CorridorZ * far));
                path.Add(new Vector3(to.x, yL, CorridorZ * far));
            }
            path.Add(to);
        }

        public static Vector3 PossessStart(Vector3 shipPos, float far, out bool openCutaway)
        {
            openCutaway = true;
            return Clamp(shipPos, far);
        }
    }

    /// <summary>
    /// PK 42D: the 3D crew habitat inside the landed Starship, built once from boxes, rings and domes (one mesh) under
    /// the ship's frame. Cutaway open: the hull skin, flaps and tiles turn invisible (engines and airbags stay) and a
    /// cut shell with ring frames shows both decks; closed: interior off, hull back. Visual only.
    /// </summary>
    public sealed class MainGameStarshipInterior : MonoBehaviour
    {
        public static MainGameStarshipInterior Current { get; private set; }
        public static bool IsOpen => Current != null && Current.open;
        public static bool OpenedBySpectate { get; private set; }
        /// <summary>
        /// HGW-183 (Brian t810u "I didn't even want the starship with a cutaway"): first-person ride-along aboard. The deck and its crew
        /// are live but the hull keeps its skin (no cutaway) and a lining closes the near side and roof from inside.
        /// </summary>
        public static bool Enclosed { get; private set; }

        public static void SetEnclosed(bool on)
        {
            // Ride-along cameras stay enclosed. Enter Ship uses the cutaway (OpenCutaway sets Enclosed from bySpectate).
            Enclosed = true;
            if (Current != null && Current.open) Current.SetOpen(true);
        }
        static float nextEnsure;

        Transform cp;
        Renderer hull;
        Material[] hullMats, hullCutMats;
        GameObject geo, upperGeo;
        GameObject enclosure; // HGW-183: lining for the near side and roof, on only while Enclosed
        MeshFilter mfEnclosure;
        MeshFilter mf, mfUpper;
        GameObject nearLower, nearUpper; // HGW-184: near-side rooms and bulkheads (mirror of the far side), on only while Enclosed
        MeshFilter mfNearLower, mfNearUpper;
        bool upperShown = true;
        bool open;
        float nextSide;
        string baySig;
        int bayVer = -1;
        float bayFar;
        public float Far { get; private set; } = 1f;
        public int Version { get; private set; }
        public Transform Root => transform;
        /// <summary>PK 42D v4: parent for lower-deck and hold props (on while the cutaway is open).</summary>
        public Transform LowerRoot => geo != null ? geo.transform : transform;
        /// <summary>PK 42D v4: parent for upper-deck props (lifts away with the upper deck).</summary>
        public Transform UpperRoot => upperGeo != null ? upperGeo.transform : LowerRoot;

        /// <summary>Clear the ensure cooldown after rebuilding the Starship so Tab / Enter Ship works immediately.</summary>
        public static void ResetEnsureCooldown() => nextEnsure = 0f;

        public static MainGameStarshipInterior Ensure()
        {
            if (Current != null && Current.cp != null) return Current;
            if (Time.unscaledTime < nextEnsure) return null;
            nextEnsure = Time.unscaledTime + 1f;
            if (!StarshipCommandPostMesh.UseStarship) return null;
            var cp = StarshipCommandPostMesh.FindCommandPost();
            if (cp == null) return null;
            var f = StarshipCommandPostMesh.ShipFrame(cp);
            if (f == null || f == cp) return null;
            // Script reload: the scene keeps the StarshipInterior3D object, but Current and the private child references are lost.
            // Reconnect to the existing interior instead of spawning a duplicate next to the stale one.
            var kept = FindExistingInterior(f);
            if (kept != null)
            {
                kept.cp = cp;
                if (kept.hull == null) kept.hull = f.GetComponent<Renderer>();
                kept.RelinkBuiltParts();
                Current = kept;
                return kept;
            }
            var go = new GameObject("StarshipInterior3D");
            go.transform.SetParent(f, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            go.transform.localScale = Vector3.one * StarshipCommandPostMesh.MeterToLocal;
            var me = go.AddComponent<MainGameStarshipInterior>();
            me.cp = cp;
            me.hull = f.GetComponent<Renderer>();
            me.Build();
            Current = me;
            return me;
        }

        /// <summary>An interior already built under this ship frame (left over after a script reload). Extra copies are removed.</summary>
        static MainGameStarshipInterior FindExistingInterior(Transform frame)
        {
            MainGameStarshipInterior keep = null;
            for (int i = frame.childCount - 1; i >= 0; i--)
            {
                var c = frame.GetChild(i);
                if (c.name != "StarshipInterior3D") continue;
                var it = c.GetComponent<MainGameStarshipInterior>();
                if (it == null) continue;
                if (keep == null) { keep = it; continue; }
                // Prefer the copy whose Geometry is switched on (the one that was open); drop the other.
                var kg = keep.transform.Find("Geometry");
                var cg = c.Find("Geometry");
                if ((kg == null || !kg.gameObject.activeSelf) && cg != null && cg.gameObject.activeSelf)
                {
                    Destroy(keep.gameObject);
                    keep = it;
                }
                else Destroy(c.gameObject);
            }
            return keep;
        }

        /// <summary>Reconnect the child objects and mesh filters a script reload forgot, and put the upper deck back in step with upperShown.</summary>
        void RelinkBuiltParts()
        {
            var g = transform.Find("Geometry");
            if (g == null) { Build(); return; }
            geo = g.gameObject;
            mf = geo.GetComponent<MeshFilter>();
            var u = g.Find("UpperDeck");
            if (u == null) u = MakePlainPart("UpperDeck", g, out _).transform; // rebuilt in place below, under the existing Geometry
            upperGeo = u.gameObject;
            mfUpper = upperGeo.GetComponent<MeshFilter>();
            var e = g.Find("Enclosure");
            enclosure = e != null ? e.gameObject : null;
            mfEnclosure = enclosure != null ? enclosure.GetComponent<MeshFilter>() : null;
            var nl = g.Find("NearSide");
            nearLower = nl != null ? nl.gameObject : null;
            mfNearLower = nearLower != null ? nearLower.GetComponent<MeshFilter>() : null;
            var nu = u.Find("NearSideUpper");
            nearUpper = nu != null ? nu.gameObject : null;
            mfNearUpper = nearUpper != null ? nearUpper.GetComponent<MeshFilter>() : null;
            if (mf == null || mfUpper == null || enclosure == null || nearLower == null || nearUpper == null)
            {
                // A part is missing: rebuild the pieces under the existing Geometry instead of adding a second one.
                if (enclosure == null) { enclosure = MakePlainPart("Enclosure", geo.transform, out mfEnclosure); enclosure.SetActive(false); }
                if (nearLower == null) nearLower = MakeNearPart("NearSide", geo.transform, out mfNearLower);
                if (nearUpper == null) nearUpper = MakeNearPart("NearSideUpper", upperGeo.transform, out mfNearUpper);
                if (mf == null) mf = geo.AddComponent<MeshFilter>();
                if (mfUpper == null) mfUpper = upperGeo.AddComponent<MeshFilter>();
                bool wasOpen = geo.activeSelf;
                open = wasOpen;
                Build();
            }
            open = geo.activeSelf; // the cutaway was open if its geometry is switched on
            // Hull materials are left alone: after a reload the hull may already wear the cutaway materials, and saving
            // those as the originals would leave the skin invisible once the cutaway closes.
            bool nearOn = open && Enclosed;
            StarshipInteriorDeck.NearSideWalls = nearOn;
            if (enclosure.activeSelf != (open && Enclosed)) enclosure.SetActive(open && Enclosed);
            if (nearLower.activeSelf != nearOn) nearLower.SetActive(nearOn);
            if (nearUpper.activeSelf != nearOn) nearUpper.SetActive(nearOn);
            upperShown = true;
            SnapUpperDeckLift();
        }

        /// <summary>
        /// HGW-329: keep a third-person / Enter Ship camera inside the enclosed hull lining (walls, roof and belly),
        /// so the closed hull skin never blocks the view. Input and output are world positions.
        /// </summary>
        public Vector3 ClampCameraInsideWorld(Vector3 world)
        {
            Vector3 m = ToShip(world);
            m.x = Mathf.Clamp(m.x, StarshipCommandPostMesh.AftX + 1.5f, StarshipCommandPostMesh.NoseStartX + 2f);
            float axis = StarshipCommandPostMesh.AxisY;
            float dy = m.y - axis, dz = m.z;
            float rad = Mathf.Sqrt(dy * dy + dz * dz);
            float maxR = Mathf.Max(0.5f, StarshipCommandPostMesh.RadiusAt(m.x) - 0.75f);
            if (rad > maxR)
            {
                float k = maxR / rad;
                m.y = axis + dy * k;
                m.z = dz * k;
            }
            float floor = StarshipBayMap3D.HoldFloorY + 0.5f;
            if (m.y < floor) m.y = floor;
            return ToWorld(m);
        }

        public Vector3 ToWorld(Vector3 shipM) => transform.TransformPoint(shipM);
        public Vector3 ToShip(Vector3 world) => transform.InverseTransformPoint(world);

        public Vector3 ClampDotWorld(Vector3 dotWorld, float lift)
        {
            Vector3 m = StarshipInteriorDeck.Clamp(ToShip(dotWorld - Vector3.up * lift), Far);
            return ToWorld(m) + Vector3.up * lift;
        }

        /// <summary>One possessed step: from the current dot spot toward the wanted one, kept on decks and stair.</summary>
        public Vector3 ClampStepWorld(Vector3 fromDot, Vector3 toDot, float lift)
        {
            Vector3 a = ToShip(fromDot - Vector3.up * lift), b = ToShip(toDot - Vector3.up * lift);
            if (StarshipInteriorDeck.Level(a) == 2 && !(a.x >= StarshipInteriorDeck.RampTopX - 0.01f && a.x <= StarshipInteriorDeck.RampBottomX + 0.01f)
                && !StarshipInteriorDeck.OnLadder(a, Far))
                a = StarshipInteriorDeck.Clamp(a, Far);
            if (StarshipInteriorDeck.Level(a) != 2 && StarshipInteriorDeck.Level(a) != StarshipInteriorDeck.DeckAtY(a.y)) a = StarshipInteriorDeck.Clamp(a, Far);
            b.y = a.y;
            return ToWorld(StarshipInteriorDeck.Clamp(a, b, Far)) + Vector3.up * lift;
        }

        public static bool OpenCutaway(bool bySpectate)
        {
            // Outpost camps have no Starship: never open its interior there.
            if (MainGameOutpostHub.IsOutpost) return false;
            var me = Ensure();
            if (me == null) return false;
            me.PickSide();
            if (!me.open) OpenedBySpectate = bySpectate;
            else if (!bySpectate) OpenedBySpectate = false;
            // Brian 2026-12-28: restore the Starship cutaway for Enter Ship so the lower deck and hold are reachable.
            // Ride-along (bySpectate) stays enclosed.
            Enclosed = bySpectate;
            me.SetOpen(true);
            if (bySpectate) HoldSide = true;
            return true;
        }

        public static void CloseCutaway()
        {
            OpenedBySpectate = false;
            Enclosed = false;
            if (Current != null) Current.SetOpen(false);
        }

        void SetOpen(bool on)
        {
            open = on;
            if (!on) { HoldSide = false; upperShown = true; SnapUpperDeckLift(); }
            if (geo != null && geo.activeSelf != on) geo.SetActive(on);
            bool cut = on && !Enclosed; // HGW-183: enclosed (first person) keeps the hull skin
            if (enclosure != null && enclosure.activeSelf != (on && Enclosed)) enclosure.SetActive(on && Enclosed);
            bool nearOn = on && Enclosed;
            StarshipInteriorDeck.NearSideWalls = nearOn;
            if (nearLower != null && nearLower.activeSelf != nearOn) nearLower.SetActive(nearOn);
            if (nearUpper != null && nearUpper.activeSelf != nearOn) nearUpper.SetActive(nearOn);
            if (on && !UI.MainGameShipView3D.IsOpen) RefreshBayModules(true);
            if (hull == null) return;
            if (hullMats == null) BuildHullCut();
            if (hullCutMats != null) hull.sharedMaterials = cut ? hullCutMats : hullMats;
            else hull.enabled = !cut;
        }

        /// <summary>Hull materials with the skin (steel, tiles, seams, ports, flaps) swapped for an invisible one.</summary>
        void BuildHullCut()
        {
            hullMats = hull.sharedMaterials;
            var sh = Shader.Find("HDRP/Unlit");
            if (sh == null) return;
            var clear = new Material(sh) { name = "HullCutawayClear" };
            clear.SetFloat("_SurfaceType", 1f);
            clear.SetFloat("_BlendMode", 0f);
            clear.SetFloat("_ZWrite", 0f);
            clear.SetFloat("_SrcBlend", (float)BlendMode.Zero);
            clear.SetFloat("_DstBlend", (float)BlendMode.One);
            clear.SetColor("_BaseColor", new Color(0f, 0f, 0f, 0f));
            clear.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            clear.SetOverrideTag("RenderType", "Transparent");
            clear.renderQueue = (int)RenderQueue.Transparent;
            clear.SetShaderPassEnabled("ShadowCaster", false);
            clear.SetShaderPassEnabled("DepthOnly", false);
            clear.SetShaderPassEnabled("DepthNormals", false);
            hullCutMats = new Material[hullMats.Length];
            for (int i = 0; i < hullMats.Length; i++)
            {
                var m = hullMats[i];
                string n = m != null ? m.name : "";
                bool keep = n.Contains("Engine") || n.Contains("Airbag");
                hullCutMats[i] = keep ? m : clear;
            }
        }

        /// <summary>HGW-191: keep built Starship bay modules (sleeping racks, hydroponics, cargo) visible in 1st & 3rd person even when ShipView3D is closed.</summary>
        public void RefreshBayModules(bool force = false)
        {
            if (!open || UI.MainGameShipView3D.IsOpen) return;
            var ctrl = MainGameController.Instance;
            var colony = ctrl != null ? ctrl.Colony : null;
            if (colony == null) return;
            string sig = StarshipBayModules3D.Signature(colony);
            if (!force && sig == baySig && Version == bayVer && Mathf.Approximately(Far, bayFar)) return;
            baySig = sig; bayVer = Version; bayFar = Far;
            StarshipBayModules3D.Build(LowerRoot, UpperRoot, colony, Far, -1, -1, showBuildPads: false);
        }

        void Update()
        {
            TickUpperDeckLift(Time.unscaledDeltaTime);
            if (!open) return;
            if (!UI.MainGameShipView3D.IsOpen) RefreshBayModules(false);
            if (Time.unscaledTime < nextSide) return;
            nextSide = Time.unscaledTime + 0.5f;
            PickSide();
        }

        void OnDestroy()
        {
            if (Current == this) { Current = null; OpenedBySpectate = false; Enclosed = false; StarshipInteriorDeck.NearSideWalls = false; }
            if (hull != null && hullMats != null) hull.sharedMaterials = hullMats;
        }

        /// <summary>While ride-along / F-control is aboard, the cutaway side is locked so orbiting never mirrors the deck.</summary>
        public static bool HoldSide { get; set; }

        void PickSide()
        {
            if (HoldSide && open) return;
            var pi = PlayerInput.Instance;
            var cam = pi != null ? pi.GameplayCamera : Camera.main;
            if (cam == null) return;
            float want = ToShip(cam.transform.position).z < 0f ? 1f : -1f;
            if (!Mathf.Approximately(want, Far)) { Far = want; Build(); }
        }

        // ── geometry ──

        const int MSteel = 0, MFloor = 1, MPanel = 2, MWhite = 3, MNavy = 4, MCushion = 5, MStrip = 6, MScreen = 7,
            MPlant = 8, MGrow = 9, MRed = 10, MHazard = 11, MRib = 12, MTank = 13, MGlass = 14, MatCount = 15;
        static Material[] mats;

        static Material[] Materials(Renderer hullR)
        {
            if (mats != null && mats[0] != null) return mats;
            Material baseMat = null;
            if (hullR != null)
                foreach (var m in hullR.sharedMaterials)
                    if (m != null && m.name.Contains("StarshipSteel")) { baseMat = m; break; }
            Shader lit = baseMat != null ? baseMat.shader : Shader.Find("HDRP/Lit");
            mats = new Material[MatCount];
            mats[MSteel] = Make(lit, baseMat, "InteriorShell", new Color(0.70f, 0.72f, 0.76f), Color.black, 0.5f, 0.45f);
            mats[MFloor] = Make(lit, null, "InteriorFloor", new Color(0.22f, 0.24f, 0.28f), Color.black, 0.2f, 0.35f);
            mats[MPanel] = Make(lit, null, "InteriorPanel", new Color(0.80f, 0.82f, 0.85f), Color.black, 0.05f, 0.4f);
            mats[MWhite] = Make(lit, null, "InteriorWhite", new Color(0.93f, 0.93f, 0.91f), Color.black, 0.05f, 0.5f);
            mats[MNavy] = Make(lit, null, "InteriorNavy", new Color(0.08f, 0.13f, 0.30f), Color.black, 0.2f, 0.45f);
            mats[MCushion] = Make(lit, null, "InteriorCushion", new Color(0.95f, 0.48f, 0.14f), Color.black, 0f, 0.25f);
            mats[MStrip] = Make(lit, null, "InteriorStrip", new Color(1f, 0.86f, 0.62f), new Color(1f, 0.78f, 0.48f) * 2.2f, 0f, 0.5f);
            mats[MScreen] = Make(lit, null, "InteriorScreen", new Color(0.10f, 0.25f, 0.45f), new Color(0.30f, 0.65f, 1f) * 1.4f, 0f, 0.9f);
            mats[MPlant] = Make(lit, null, "InteriorPlant", new Color(0.22f, 0.62f, 0.20f), new Color(0.15f, 0.45f, 0.10f) * 0.6f, 0f, 0.3f);
            mats[MGrow] = Make(lit, null, "InteriorGrow", new Color(0.95f, 0.45f, 0.95f), new Color(1f, 0.45f, 0.95f) * 2f, 0f, 0.5f);
            mats[MRed] = Make(lit, null, "InteriorRed", new Color(0.85f, 0.12f, 0.12f), new Color(0.9f, 0.1f, 0.1f) * 0.8f, 0f, 0.4f);
            mats[MHazard] = Make(lit, null, "InteriorHazard", new Color(0.98f, 0.78f, 0.10f), Color.black, 0f, 0.3f);
            mats[MRib] = Make(lit, baseMat, "InteriorRib", new Color(0.46f, 0.49f, 0.54f), Color.black, 0.6f, 0.5f);
            mats[MTank] = Make(lit, baseMat, "InteriorTankDome", new Color(0.84f, 0.88f, 0.92f), new Color(0.25f, 0.35f, 0.45f) * 0.25f, 0.7f, 0.7f);
            mats[MGlass] = Make(lit, null, "InteriorGlazing", new Color(0.55f, 0.75f, 0.95f), new Color(0.55f, 0.72f, 0.95f) * 0.9f, 0.1f, 0.95f);
            return mats;
        }

        static Material Make(Shader sh, Material from, string name, Color c, Color emission, float metal, float smooth)
        {
            var m = from != null ? new Material(from) : new Material(sh);
            m.name = name;
            m.enableInstancing = true;
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_UnlitColorMap")) m.SetTexture("_UnlitColorMap", null);
            else if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", null);
            if (emission.maxColorComponent > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissiveColor", emission);
                if (m.HasProperty("_EmissiveExposureWeight")) m.SetFloat("_EmissiveExposureWeight", 0f);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", Color.black);
            }
            return m;
        }

        sealed class Builder
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<int>[] T;
            public float Far;
            public Builder(int subs) { T = new List<int>[subs]; for (int i = 0; i < subs; i++) T[i] = new List<int>(); }

            public void Quad(int m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                int i = V.Count;
                V.Add(a); V.Add(b); V.Add(c); V.Add(d);
                N.Add(n); N.Add(n); N.Add(n); N.Add(n);
                bool front = Vector3.Dot(Vector3.Cross(b - a, c - a), n) > 0f;
                if (front) { T[m].Add(i); T[m].Add(i + 1); T[m].Add(i + 2); T[m].Add(i); T[m].Add(i + 2); T[m].Add(i + 3); }
                else { T[m].Add(i); T[m].Add(i + 2); T[m].Add(i + 1); T[m].Add(i); T[m].Add(i + 3); T[m].Add(i + 2); }
            }

            /// <summary>Box by centre and size; z is far-relative (flipped by Far).</summary>
            public void Box(int m, float cx, float cy, float cz, float sx, float sy, float sz)
            {
                Vector3 c = new Vector3(cx, cy, cz * Far);
                Vector3 h = new Vector3(sx * 0.5f, sy * 0.5f, sz * 0.5f);
                Face(m, c, Vector3.right, h.x, Vector3.up * h.y, Vector3.forward * h.z);
                Face(m, c, Vector3.left, h.x, Vector3.up * h.y, Vector3.forward * h.z);
                Face(m, c, Vector3.up, h.y, Vector3.right * h.x, Vector3.forward * h.z);
                Face(m, c, Vector3.down, h.y, Vector3.right * h.x, Vector3.forward * h.z);
                Face(m, c, Vector3.forward, h.z, Vector3.right * h.x, Vector3.up * h.y);
                Face(m, c, Vector3.back, h.z, Vector3.right * h.x, Vector3.up * h.y);
            }

            void Face(int m, Vector3 c, Vector3 n, float d, Vector3 u, Vector3 v)
            {
                Vector3 o = c + n * d;
                Quad(m, o - u - v, o - u + v, o + u + v, o + u - v, n);
            }

            /// <summary>A sloped slab (the stair) from (x0,y0) to (x1,y1), far-relative z band.</summary>
            public void Slope(int m, float x0, float y0, float x1, float y1, float z0, float z1, float thick)
            {
                Vector3 A(float x, float y, float z) => new Vector3(x, y, z * Far);
                Vector3 up = Vector3.Cross(new Vector3(x1 - x0, y1 - y0, 0f), Vector3.forward).normalized;
                if (up.y < 0f) up = -up;
                Quad(m, A(x0, y0, z0), A(x1, y1, z0), A(x1, y1, z1), A(x0, y0, z1), up);
                Quad(m, A(x0, y0 - thick, z0), A(x1, y1 - thick, z0), A(x1, y1 - thick, z1), A(x0, y0 - thick, z1), -up);
            }
        }

        // Brian t687u/t688u (2026-12-16): the cut shell used to stop at 52 degrees, 0.95 m below the crown, so the flat cut edge read as a false top.
        // It now runs on over the far half of the roof to the crown (90 degrees); the near side and the near half of the roof stay open.
        const float CutLo = -104f, CutHi = 90f;   // t565u: near-side skin stops just under the hold floor so the Crew Quarters in the hold show in the cutaway

        void Build()
        {
            Version++;
            if (geo == null)
            {
                geo = new GameObject("Geometry");
                geo.transform.SetParent(transform, false);
                mf = geo.AddComponent<MeshFilter>();
                var mr = geo.AddComponent<MeshRenderer>();
                mr.sharedMaterials = Materials(hull);
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
                upperGeo = new GameObject("UpperDeck");
                upperGeo.transform.SetParent(geo.transform, false);
                mfUpper = upperGeo.AddComponent<MeshFilter>();
                var mu = upperGeo.AddComponent<MeshRenderer>();
                mu.sharedMaterials = Materials(hull);
                mu.shadowCastingMode = ShadowCastingMode.On;
                mu.receiveShadows = true;
                enclosure = new GameObject("Enclosure");
                enclosure.transform.SetParent(geo.transform, false);
                mfEnclosure = enclosure.AddComponent<MeshFilter>();
                var me2 = enclosure.AddComponent<MeshRenderer>();
                me2.sharedMaterials = Materials(hull);
                me2.shadowCastingMode = ShadowCastingMode.On;
                me2.receiveShadows = true;
                enclosure.SetActive(false);
                nearLower = MakeNearPart("NearSide", geo.transform, out mfNearLower);
                nearUpper = MakeNearPart("NearSideUpper", upperGeo.transform, out mfNearUpper);
            }
            else
            {
                for (int i = geo.transform.childCount - 1; i >= 0; i--)
                {
                    var c = geo.transform.GetChild(i).gameObject;
                    if (c != upperGeo && c != enclosure && c != nearLower) Destroy(c);
                }
                for (int i = upperGeo.transform.childCount - 1; i >= 0; i--)
                    if (upperGeo.transform.GetChild(i).gameObject != nearUpper) Destroy(upperGeo.transform.GetChild(i).gameObject);
                for (int i = nearLower.transform.childCount - 1; i >= 0; i--) Destroy(nearLower.transform.GetChild(i).gameObject);
                for (int i = nearUpper.transform.childCount - 1; i >= 0; i--) Destroy(nearUpper.transform.GetChild(i).gameObject);
            }
            var b = new Builder(MatCount) { Far = Far };
            var bu = new Builder(MatCount) { Far = Far };
            BuildShell(b);
            BuildTank(b);
            BuildDecks(b, bu);
            foreach (var spec in StarshipInteriorDeck.Rooms) BuildRoom(spec.Deck == 1 ? bu : b, spec);
            mf.sharedMesh = ToMesh(mf.sharedMesh, b, "StarshipInterior3D");
            mfUpper.sharedMesh = ToMesh(mfUpper.sharedMesh, bu, "StarshipInterior3D_Upper");
            var be = new Builder(MatCount) { Far = Far };
            BuildEnclosure(be);
            mfEnclosure.sharedMesh = ToMesh(mfEnclosure.sharedMesh, be, "StarshipInterior3D_Enclosure");
            foreach (var spec in StarshipInteriorDeck.Rooms) AddLight(spec);
            // HGW-184: the near side is the same rooms built mirrored (a builder with Far flipped), plus its own bulkhead halves.
            var bn = new Builder(MatCount) { Far = -Far };
            var bnu = new Builder(MatCount) { Far = -Far };
            BuildNearSide(bn, bnu);
            foreach (var spec in StarshipInteriorDeck.Rooms) BuildRoom(spec.Deck == 1 ? bnu : bn, spec, true);
            mfNearLower.sharedMesh = ToMesh(mfNearLower.sharedMesh, bn, "StarshipInterior3D_NearSide");
            mfNearUpper.sharedMesh = ToMesh(mfNearUpper.sharedMesh, bnu, "StarshipInterior3D_NearSideUpper");
            foreach (var spec in StarshipInteriorDeck.Rooms) AddLight(spec, true);
            SetOpen(open);
        }

        GameObject MakePlainPart(string name, Transform parent, out MeshFilter filter) => MakeNearPart(name, parent, out filter);

        GameObject MakeNearPart(string name, Transform parent, out MeshFilter filter)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            filter = go.AddComponent<MeshFilter>();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = Materials(hull);
            r.shadowCastingMode = ShadowCastingMode.On;
            r.receiveShadows = true;
            go.SetActive(false);
            return go;
        }

        /// <summary>One bulkhead half: panel from the centre doorway out to the hull, and its door post (z far-relative to the builder).</summary>
        static void BulkheadHalf(Builder B, float bx, int deck)
        {
            float y = StarshipInteriorDeck.DeckY(deck);
            float hw = StarshipInteriorDeck.WidthAt(bx, y + 1f) + 0.3f, zd = StarshipInteriorDeck.DoorHalf, h = deck == 0 ? Mathf.Min(2.6f, StarshipInteriorDeck.DeckGap - 0.2f) : 2.4f;
            B.Box(MPanel, bx, y + h * 0.5f, (zd + hw) * 0.5f, StarshipInteriorDeck.BulkheadHalf * 2f, h, hw - zd);
            B.Box(MNavy, bx, y + h * 0.5f, zd, 0.32f, h, 0.2f);                              // door post
        }

        /// <summary>HGW-184: near-side bulkhead halves on both decks and the near-wall hold lockers (builders mirrored).</summary>
        void BuildNearSide(Builder bn, Builder bnu)
        {
            for (int deck = 0; deck < 2; deck++)
                foreach (float bx in StarshipInteriorDeck.Bulkheads(deck)) BulkheadHalf(deck == 1 ? bnu : bn, bx, deck);
            BuildHoldLockers(bn);
            BuildHoldFurnishings(bn, near: true);
        }

        /// <summary>
        /// HGW-184: stowage lockers high on the hold wall (one row each side), above the bunk racks and crates and clear of
        /// the hatch ladder, so the sleeping and storage hold reads the same on both sides.
        /// </summary>
        static void BuildHoldLockers(Builder b)
        {
            float hy = StarshipBayMap3D.HoldFloorY, y0 = hy + 1.75f, y1 = Mathf.Min(hy + 2.35f, StarshipInteriorDeck.LowerY - 0.3f);
            if (y1 - y0 < 0.3f) return;
            for (float x = StarshipInteriorDeck.AftX + 0.5f; x + 1.1f < 8.6f; x += 1.25f)
            {
                float cx = x + 0.55f;
                if (cx > StarshipInteriorDeck.HatchX0 - 1.0f && cx < StarshipInteriorDeck.HatchX1 + 1.0f) continue; // the hatch ladder
                float zw = Mathf.Min(StarshipInteriorDeck.WidthAt(x, y0), StarshipInteriorDeck.WidthAt(x + 1.1f, y0));
                if (zw < 1.6f) continue;
                float zc = zw + 0.05f, ym = (y0 + y1) * 0.5f;
                b.Box(MPanel, cx, ym, zc, 1.1f, y1 - y0, 0.5f);
                b.Box(MNavy, cx, ym, zc - 0.26f, 0.03f, y1 - y0 - 0.06f, 0.02f);              // door seam
                b.Box(MNavy, cx - 0.12f, ym, zc - 0.27f, 0.04f, 0.18f, 0.03f);                 // handles
                b.Box(MNavy, cx + 0.12f, ym, zc - 0.27f, 0.04f, 0.18f, 0.03f);
                b.Box(MHazard, cx, y1 - 0.08f, zc - 0.26f, 0.5f, 0.05f, 0.02f);                // label strip
            }
        }

        /// <summary>
        /// HGW-189: tasteful baseline cargo/storage, life-support tanks, utility racks and compact stowage/sleeping
        /// modules tucked cleanly along the curved hold walls, leaving the center corridor, hatch ladder, and
        /// buildable Crew Quarters bays completely clear.
        /// </summary>
        static void BuildHoldFurnishings(Builder b, bool near)
        {
            float hy = StarshipBayMap3D.HoldFloorY;
            if (near)
            {
                // Pressurized O2 & water storage tanks (aft-most bay, x = -20.2 .. -16.8)
                for (int i = 0; i < 3; i++)
                {
                    float tx = -19.6f + i * 1.15f;
                    float zw = StarshipInteriorDeck.WidthAt(tx, hy + 0.6f);
                    if (zw < 1.8f) continue;
                    float zc = zw - 0.36f;
                    b.Box(MNavy, tx, hy + 0.08f, zc, 0.92f, 0.16f, 0.62f);
                    b.Box(MTank, tx, hy + 0.78f, zc, 0.72f, 1.24f, 0.52f);
                    b.Box(MNavy, tx, hy + 0.45f, zc - 0.27f, 0.76f, 0.07f, 0.04f);
                    b.Box(MNavy, tx, hy + 1.10f, zc - 0.27f, 0.76f, 0.07f, 0.04f);
                    b.Box(MStrip, tx, hy + 1.28f, zc - 0.27f, 0.34f, 0.05f, 0.03f);
                }
                // Strapped supply pallets & cargo crates (x = -16.0 .. -10.8)
                for (int i = 0; i < 4; i++)
                {
                    float cx = -15.6f + i * 1.35f;
                    float zw = StarshipInteriorDeck.WidthAt(cx, hy + 0.5f);
                    if (zw < 1.8f) continue;
                    float zc = zw - 0.42f;
                    float h1 = (i % 2 == 0) ? 0.86f : 0.68f;
                    b.Box(MNavy, cx, hy + 0.05f, zc, 1.12f, 0.10f, 0.78f);
                    b.Box(MPanel, cx, hy + 0.10f + h1 * 0.5f, zc, 1.02f, h1, 0.70f);
                    b.Box(MHazard, cx, hy + 0.10f + h1 * 0.5f, zc - 0.36f, 1.04f, 0.09f, 0.03f);
                    if (i % 2 == 1)
                        b.Box(MWhite, cx, hy + 0.10f + h1 + 0.24f, zc + 0.04f, 0.72f, 0.48f, 0.56f);
                }
                // Utility & environmental racks (x = -10.0 .. -6.8)
                for (int i = 0; i < 2; i++)
                {
                    float rx = -9.4f + i * 1.65f;
                    float zw = StarshipInteriorDeck.WidthAt(rx, hy + 0.7f);
                    if (zw < 1.8f) continue;
                    float zc = zw - 0.34f;
                    b.Box(MNavy, rx, hy + 0.82f, zc, 1.35f, 1.64f, 0.56f);
                    b.Box(MPanel, rx, hy + 0.45f, zc - 0.26f, 1.22f, 0.58f, 0.06f);
                    b.Box(MPanel, rx, hy + 1.18f, zc - 0.26f, 1.22f, 0.58f, 0.06f);
                    b.Box(MScreen, rx - 0.32f, hy + 1.22f, zc - 0.30f, 0.38f, 0.22f, 0.02f);
                    b.Box(MStrip, rx + 0.28f, hy + 1.22f, zc - 0.30f, 0.32f, 0.05f, 0.02f);
                }
            }
            // HGW-191: keep the far wall at x = -6..+9 clear for buildable Crew Quarters bays, hatch ladder, and walkway.
        }

        static Mesh ToMesh(Mesh mesh, Builder b, string name)
        {
            if (mesh == null) mesh = new Mesh { name = name };
            mesh.Clear();
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(b.V);
            mesh.SetNormals(b.N);
            mesh.subMeshCount = MatCount;
            for (int i = 0; i < MatCount; i++) mesh.SetTriangles(b.T[i], i);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Following someone on the lower deck: lift the upper deck away (floor, rooms and its crew) so the camera
        /// looks straight into the lower rooms. True whenever nobody below is being followed.
        /// </summary>
        public static bool UpperDeckShown => Current == null || Current.upperShown;

        public static void ShowUpperDeck(bool on)
        {
            var me = Current;
            if (me == null) return;
            // Already shown but the UpperDeck object is off or lifted (e.g. after a script reload): put it back.
            if (me.upperShown == on)
            {
                if (on) me.RestoreUpperDeckIfShown();
                return;
            }
            me.upperShown = on;
            // Showing: the deck is switched on at once and glides back down into place.
            if (on && me.upperGeo != null && !me.upperGeo.activeSelf) me.upperGeo.SetActive(true);
        }

        /// <summary>How far (ship metres) the upper deck rises before it is switched off.</summary>
        public const float UpperDeckLiftMeters = 7f;
        /// <summary>Seconds for the upper deck to lift away or settle back.</summary>
        public const float UpperDeckLiftSeconds = 0.6f;
        float upperLift; // 0 = in place, 1 = lifted away and hidden

        /// <summary>0 = upper deck in place, 1 = fully lifted away (tests / diagnostics).</summary>
        public float UpperDeckLift => upperLift;

        /// <summary>
        /// Glides the upper deck up and out of sight (or back down) instead of popping it off in one frame,
        /// which read as the camera jumping when the followed colonist changed decks on the stair.
        /// </summary>
        void TickUpperDeckLift(float dt)
        {
            if (upperGeo == null) return;
            float want = upperShown ? 0f : 1f;
            if (upperLift == want)
            {
                if (want >= 1f && upperGeo.activeSelf) upperGeo.SetActive(false);
                if (want <= 0f) RestoreUpperDeckIfShown();
                return;
            }
            if (!upperGeo.activeSelf) upperGeo.SetActive(true);
            upperLift = Mathf.MoveTowards(upperLift, want, Mathf.Max(0f, dt) / UpperDeckLiftSeconds);
            float e = upperLift * upperLift * (3f - 2f * upperLift);
            upperGeo.transform.localPosition = new Vector3(0f, e * UpperDeckLiftMeters, 0f);
            if (upperLift >= 1f) upperGeo.SetActive(false);
        }

        /// <summary>Upper deck meant to be shown: make sure it is switched on and sitting in place.</summary>
        void RestoreUpperDeckIfShown()
        {
            if (!upperShown || upperGeo == null || upperLift != 0f) return;
            if (upperGeo.transform.localPosition != Vector3.zero) upperGeo.transform.localPosition = Vector3.zero;
            if (!upperGeo.activeSelf) upperGeo.SetActive(true);
        }

        /// <summary>Put the upper deck straight into its shown / hidden state (cutaway closed, tests).</summary>
        void SnapUpperDeckLift()
        {
            upperLift = upperShown ? 0f : 1f;
            if (upperGeo == null) return;
            upperGeo.transform.localPosition = new Vector3(0f, upperLift * UpperDeckLiftMeters, 0f);
            upperGeo.SetActive(upperShown);
        }

        Vector3 RingPoint(float x, float r, float t) =>
            new Vector3(x, StarshipCommandPostMesh.AxisY + r * Mathf.Sin(t), r * Mathf.Cos(t) * Far);

        /// <summary>Cut shell (near side and roof removed, inner and outer faces) plus ring frames every 2.4 m.</summary>
        void BuildShell(Builder b)
        {
            float a0 = CutLo * Mathf.Deg2Rad, a1 = CutHi * Mathf.Deg2Rad;
            const int segA = 22;
            float x0 = StarshipCommandPostMesh.AftX + 0.6f, x1 = StarshipCommandPostMesh.TipX - 0.8f;
            int segX = Mathf.CeilToInt((x1 - x0) / 1.25f);
            for (int i = 0; i < segX; i++)
            {
                float xa = Mathf.Lerp(x0, x1, i / (float)segX), xb = Mathf.Lerp(x0, x1, (i + 1) / (float)segX);
                float ra = StarshipCommandPostMesh.RadiusAt(xa), rb = StarshipCommandPostMesh.RadiusAt(xb);
                for (int j = 0; j < segA; j++)
                {
                    float ta = Mathf.Lerp(a0, a1, j / (float)segA), tb = Mathf.Lerp(a0, a1, (j + 1) / (float)segA);
                    float tm = (ta + tb) * 0.5f;
                    Vector3 radial = new Vector3(0f, Mathf.Sin(tm), Mathf.Cos(tm) * Far);
                    b.Quad(MSteel, RingPoint(xa, ra, ta), RingPoint(xb, rb, ta), RingPoint(xb, rb, tb), RingPoint(xa, ra, tb), radial);
                    b.Quad(MPanel, RingPoint(xa, ra - 0.15f, ta), RingPoint(xb, rb - 0.15f, ta), RingPoint(xb, rb - 0.15f, tb), RingPoint(xa, ra - 0.15f, tb), -radial);
                }
            }
            // Ring frames: a deep rib inside the skin, the classic look of a cylindrical pressure hull.
            for (float x = StarshipInteriorDeck.AftX + 1.2f; x < StarshipCommandPostMesh.TipX - 3f; x += 2.4f)
            {
                float r = StarshipCommandPostMesh.RadiusAt(x) - 0.15f, w = 0.11f;
                for (int j = 0; j < segA; j++)
                {
                    float ta = Mathf.Lerp(a0, a1, j / (float)segA), tb = Mathf.Lerp(a0, a1, (j + 1) / (float)segA);
                    float tm = (ta + tb) * 0.5f;
                    Vector3 radial = new Vector3(0f, Mathf.Sin(tm), Mathf.Cos(tm) * Far);
                    float ri = r - 0.28f;
                    b.Quad(MRib, RingPoint(x - w, ri, ta), RingPoint(x + w, ri, ta), RingPoint(x + w, ri, tb), RingPoint(x - w, ri, tb), -radial);
                    b.Quad(MRib, RingPoint(x - w, r, ta), RingPoint(x - w, ri, ta), RingPoint(x - w, ri, tb), RingPoint(x - w, r, tb), Vector3.left);
                    b.Quad(MRib, RingPoint(x + w, r, ta), RingPoint(x + w, ri, ta), RingPoint(x + w, ri, tb), RingPoint(x + w, r, tb), Vector3.right);
                }
            }
        }

        /// <summary>
        /// HGW-183: inner lining and ring frames all the way round (Brian t811u: only one side showed), plus the nose-cone lining
        /// and a cap at the tip. Both faces are drawn so the lining reads from inside whichever way a face winds. The hull skin outside is the real hull.
        /// </summary>
        void BuildEnclosure(Builder b)
        {
            float a0 = 0f, a1 = Mathf.PI * 2f;
            const int segA = 36;
            float x0 = StarshipCommandPostMesh.AftX + 0.6f, x1 = StarshipCommandPostMesh.TipX - 0.8f;
            // Nose cone beyond the lining's end, all round, down to where the tip is too narrow to stand in, then a cap.
            float nx1 = x1;
            while (nx1 < StarshipCommandPostMesh.TipX - 0.05f && StarshipCommandPostMesh.RadiusAt(nx1 + 0.25f) > 0.45f) nx1 += 0.25f;
            int segX = Mathf.CeilToInt((nx1 - x0) / 1.25f);
            for (int i = 0; i < segX; i++)
            {
                float xa = Mathf.Lerp(x0, nx1, i / (float)segX), xb = Mathf.Lerp(x0, nx1, (i + 1) / (float)segX);
                float ra = Mathf.Max(0.05f, StarshipCommandPostMesh.RadiusAt(xa)), rb = Mathf.Max(0.05f, StarshipCommandPostMesh.RadiusAt(xb));
                for (int j = 0; j < segA; j++)
                {
                    float ta = Mathf.Lerp(a0, a1, j / (float)segA), tb = Mathf.Lerp(a0, a1, (j + 1) / (float)segA);
                    float tm = (ta + tb) * 0.5f;
                    Vector3 radial = new Vector3(0f, Mathf.Sin(tm), Mathf.Cos(tm) * Far);
                    b.Quad(MPanel, RingPoint(xa, ra - 0.15f, ta), RingPoint(xb, rb - 0.15f, ta), RingPoint(xb, rb - 0.15f, tb), RingPoint(xa, ra - 0.15f, tb), -radial);
                    b.Quad(MPanel, RingPoint(xa, ra - 0.15f, ta), RingPoint(xb, rb - 0.15f, ta), RingPoint(xb, rb - 0.15f, tb), RingPoint(xa, ra - 0.15f, tb), radial);
                }
            }
            for (float x = StarshipInteriorDeck.AftX + 1.2f; x < StarshipCommandPostMesh.TipX - 3f; x += 2.4f)
            {
                float r = StarshipCommandPostMesh.RadiusAt(x) - 0.15f, w = 0.11f;
                for (int j = 0; j < segA; j++)
                {
                    float ta = Mathf.Lerp(a0, a1, j / (float)segA), tb = Mathf.Lerp(a0, a1, (j + 1) / (float)segA);
                    float tm = (ta + tb) * 0.5f;
                    Vector3 radial = new Vector3(0f, Mathf.Sin(tm), Mathf.Cos(tm) * Far);
                    float ri = r - 0.28f;
                    b.Quad(MRib, RingPoint(x - w, ri, ta), RingPoint(x + w, ri, ta), RingPoint(x + w, ri, tb), RingPoint(x - w, ri, tb), -radial);
                    b.Quad(MRib, RingPoint(x - w, ri, ta), RingPoint(x + w, ri, ta), RingPoint(x + w, ri, tb), RingPoint(x - w, ri, tb), radial);
                    b.Quad(MRib, RingPoint(x - w, r, ta), RingPoint(x - w, ri, ta), RingPoint(x - w, ri, tb), RingPoint(x - w, r, tb), Vector3.left);
                    b.Quad(MRib, RingPoint(x + w, r, ta), RingPoint(x + w, ri, ta), RingPoint(x + w, ri, tb), RingPoint(x + w, r, tb), Vector3.right);
                }
            }
            float rc = Mathf.Max(0.05f, StarshipCommandPostMesh.RadiusAt(nx1) - 0.15f);
            Vector3 capC = new Vector3(nx1, StarshipCommandPostMesh.AxisY, 0f);
            for (int j = 0; j < segA; j++)
            {
                float ta = Mathf.Lerp(a0, a1, j / (float)segA), tb = Mathf.Lerp(a0, a1, (j + 1) / (float)segA);
                b.Quad(MPanel, capC, RingPoint(nx1, rc, ta), RingPoint(nx1, rc, tb), capC, Vector3.left);
                b.Quad(MPanel, capC, RingPoint(nx1, rc, ta), RingPoint(nx1, rc, tb), capC, Vector3.right);
            }
        }

        /// <summary>Aft of the habitat: the methalox tank, its forward dome bulging back behind the pressure bulkhead.</summary>
        void BuildTank(Builder b)
        {
            float a0 = CutLo * Mathf.Deg2Rad, a1 = CutHi * Mathf.Deg2Rad;
            const int segA = 18, segD = 7;
            float R = StarshipCommandPostMesh.Radius - 0.2f;
            foreach (var dome in new[] { (x: StarshipInteriorDeck.AftX - 0.3f, dir: -1f, depth: 2.6f), (x: StarshipCommandPostMesh.AftX + 3.2f, dir: 1f, depth: 2.2f) })
            {
                for (int k = 0; k < segD; k++)
                {
                    float pa = k / (float)segD * Mathf.PI * 0.5f, pb = (k + 1) / (float)segD * Mathf.PI * 0.5f;
                    float ra = R * Mathf.Cos(pa), rb = R * Mathf.Cos(pb);
                    float xa = dome.x + dome.dir * dome.depth * Mathf.Sin(pa), xb = dome.x + dome.dir * dome.depth * Mathf.Sin(pb);
                    for (int j = 0; j < segA; j++)
                    {
                        float ta = Mathf.Lerp(a0, a1, j / (float)segA), tb = Mathf.Lerp(a0, a1, (j + 1) / (float)segA);
                        float tm = (ta + tb) * 0.5f, pm = (pa + pb) * 0.5f;
                        Vector3 n = new Vector3(dome.dir * Mathf.Sin(pm), Mathf.Cos(pm) * Mathf.Sin(tm), Mathf.Cos(pm) * Mathf.Cos(tm) * Far).normalized;
                        b.Quad(MTank, RingPoint(xa, ra, ta), RingPoint(xb, rb, ta), RingPoint(xb, rb, tb), RingPoint(xa, ra, tb), n);
                        b.Quad(MTank, RingPoint(xa, ra, ta), RingPoint(xb, rb, ta), RingPoint(xb, rb, tb), RingPoint(xa, ra, tb), -n);
                    }
                }
            }
            // A couple of feed lines along the tank floor.
            float ty = StarshipCommandPostMesh.AxisY - 3.1f;
            b.Box(MRib, (StarshipCommandPostMesh.AftX + StarshipInteriorDeck.AftX) * 0.5f, ty, 1.2f, 6.5f, 0.25f, 0.25f);
            b.Box(MRib, (StarshipCommandPostMesh.AftX + StarshipInteriorDeck.AftX) * 0.5f, ty, 2.0f, 6.5f, 0.18f, 0.18f);
        }

        /// <summary>Brian t640u: the way down to the hold bunks: hazard-rimmed floor hatch, a guard rail, and a steep ship ladder.</summary>
        void BuildHoldHatch(Builder b, float lo)
        {
            float x0 = StarshipInteriorDeck.HatchX0, x1 = StarshipInteriorDeck.HatchX1, z0 = StarshipInteriorDeck.HatchZ0, z1 = StarshipInteriorDeck.HatchZ1;
            float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
            b.Box(MHazard, cx, lo + 0.01f, z0 - 0.04f, x1 - x0 + 0.16f, 0.03f, 0.08f);
            b.Box(MHazard, cx, lo + 0.01f, z1 + 0.04f, x1 - x0 + 0.16f, 0.03f, 0.08f);
            b.Box(MHazard, x0 - 0.04f, lo + 0.01f, cz, 0.08f, 0.03f, z1 - z0);
            b.Box(MHazard, x1 + 0.04f, lo + 0.01f, cz, 0.08f, 0.03f, z1 - z0);
            b.Box(MNavy, x0 - 0.06f, lo + 0.95f, cz, 0.05f, 0.05f, z1 - z0);                 // guard rail on the stair side
            foreach (float pz in new[] { z0, z1 }) b.Box(MNavy, x0 - 0.06f, lo + 0.48f, pz, 0.05f, 0.95f, 0.05f);
            foreach (float gx in new[] { -0.42f, 0.42f })
                b.Box(MNavy, StarshipInteriorDeck.HatchX + gx, lo + 0.5f, StarshipInteriorDeck.HoldLadderTopZ + 0.05f, 0.05f, 1.0f, 0.05f); // grab handles
            // Ship ladder: wider rungs and stringer pieces along the slope from the hatch down to the hold floor.
            float hy = StarshipBayMap3D.HoldFloorY, ty = lo, zt = StarshipInteriorDeck.HoldLadderTopZ + 0.05f, zf = StarshipInteriorDeck.HoldLadderFootZ + 0.05f;
            int n = 9;
            for (int i = 0; i <= n; i++)
            {
                float f = i / (float)n, yy = Mathf.Lerp(hy, ty, f), zz = Mathf.Lerp(zf, zt, f);
                if (i > 0 && i < n) b.Box(MHazard, StarshipInteriorDeck.HatchX, yy, zz, 0.72f, 0.045f, 0.14f);
                if (i < n)
                {
                    float f2 = (i + 0.5f) / n, ym = Mathf.Lerp(hy, ty, f2), zm = Mathf.Lerp(zf, zt, f2);
                    foreach (float sx in new[] { -0.38f, 0.38f })
                        b.Box(MNavy, StarshipInteriorDeck.HatchX + sx, ym, zm, 0.06f, (ty - hy) / n + 0.03f, 0.09f);
                }
            }
        }

        void BuildDecks(Builder b, Builder bu)
        {
            float lo = StarshipInteriorDeck.LowerY, up = StarshipInteriorDeck.UpperY;
            for (int deck = 0; deck < 2; deck++)
            {
                float y = StarshipInteriorDeck.DeckY(deck);
                var B = deck == 1 ? bu : b;
                float xEnd = StarshipInteriorDeck.DeckXMax(deck);
                for (float x = StarshipInteriorDeck.AftX; x < xEnd - 0.01f; x += 1f)
                {
                    float xe = Mathf.Min(xEnd, x + 1f), cx = (x + xe) * 0.5f;
                    float hw = Mathf.Min(StarshipInteriorDeck.WidthAt(x, y), StarshipInteriorDeck.WidthAt(xe, y)) + 0.3f;
                    if (hw < 0.3f) continue;
                    bool well = deck == 1 && xe > StarshipInteriorDeck.RampTopX && x < StarshipInteriorDeck.RampBottomX;
                    if (well)
                    {
                        float zl = StarshipInteriorDeck.BandLo - 0.1f, zh = StarshipInteriorDeck.BandHi + 0.1f;
                        B.Box(MFloor, cx, y - 0.1f, (-hw + zl) * 0.5f, xe - x, 0.2f, zl + hw);
                        B.Box(MFloor, cx, y - 0.1f, (zh + hw) * 0.5f, xe - x, 0.2f, hw - zh);
                        B.Box(MNavy, cx, y + 0.5f, zl - 0.03f, xe - x, 0.05f, 0.05f); // well rail
                    }
                    else if (deck == 0 && xe > StarshipInteriorDeck.HatchX0 && x < StarshipInteriorDeck.HatchX1)
                    {
                        // Floor round the hold hatch (Brian t640u).
                        float h0 = StarshipInteriorDeck.HatchZ0, h1 = StarshipInteriorDeck.HatchZ1, hx0 = StarshipInteriorDeck.HatchX0, hx1 = StarshipInteriorDeck.HatchX1;
                        B.Box(MFloor, cx, y - 0.1f, (-hw + h0) * 0.5f, xe - x, 0.2f, h0 + hw);
                        if (hw > h1) B.Box(MFloor, cx, y - 0.1f, (h1 + hw) * 0.5f, xe - x, 0.2f, hw - h1);
                        if (hx0 > x) B.Box(MFloor, (x + hx0) * 0.5f, y - 0.1f, (h0 + h1) * 0.5f, hx0 - x, 0.2f, h1 - h0);
                        if (xe > hx1) B.Box(MFloor, (hx1 + xe) * 0.5f, y - 0.1f, (h0 + h1) * 0.5f, xe - hx1, 0.2f, h1 - h0);
                    }
                    else B.Box(MFloor, cx, y - 0.1f, 0f, xe - x, 0.2f, hw * 2f);
                    B.Box(MNavy, cx, y - 0.25f, -hw + 0.05f, xe - x, 0.3f, 0.1f);                                         // deck edge
                    B.Box(MNavy, cx, y + 0.005f, StarshipInteriorDeck.CorridorZ, xe - x, 0.01f, 0.45f);                       // corridor runner
                    if (deck == 1)
                    {
                        B.Box(MNavy, cx, y + 0.95f, -hw + 0.15f, xe - x, 0.05f, 0.05f);                                   // deck-edge rail
                        B.Box(MNavy, x + 0.05f, y + 0.47f, -hw + 0.15f, 0.04f, 0.95f, 0.04f);
                    }
                }
                // Aft pressure bulkhead (both decks).
                float hwA = StarshipInteriorDeck.WidthAt(StarshipInteriorDeck.AftX, y + 1f) + 0.3f;
                float aftH = deck == 0 ? StarshipInteriorDeck.DeckGap - 0.2f : 2.7f;
                B.Box(MPanel, StarshipInteriorDeck.AftX, y + aftH * 0.5f, 0f, 0.2f, aftH, hwA * 2f);
                // Room bulkheads (HGW-184): far half here, near half in the first-person near side; a framed doorway in the middle.
                foreach (float bx in StarshipInteriorDeck.Bulkheads(deck))
                {
                    float zd = StarshipInteriorDeck.DoorHalf, h = deck == 0 ? Mathf.Min(2.6f, StarshipInteriorDeck.DeckGap - 0.2f) : 2.4f;
                    float headY = Mathf.Min(2.15f, h - 0.08f);
                    BulkheadHalf(B, bx, deck);
                    B.Box(MNavy, bx, y + headY, 0f, 0.32f, 0.16f, zd * 2f + 0.2f);                  // door head
                    B.Box(MStrip, bx, y + headY - 0.1f, 0f, 0.34f, 0.05f, zd * 1.6f);
                }
            }
            // PK 42D v4: under-deck hold floor (cargo bays and two bunk rooms from the old map).
            for (float hx = StarshipInteriorDeck.AftX; hx < 9f - 0.01f; hx += 1f)
            {
                float hy = StarshipBayMap3D.HoldFloorY, hcx = hx + 0.5f;
                float hwH = Mathf.Min(StarshipInteriorDeck.WidthAt(hx, hy + 0.1f), StarshipInteriorDeck.WidthAt(hx + 1f, hy + 0.1f)) + 0.3f;
                if (hwH > 0.3f) b.Box(MFloor, hcx, hy - 0.06f, 0f, 1f, 0.12f, hwH * 2f);
            }
            var holdPosts = new HashSet<float>();
            foreach (var hz in StarshipBayMap3D.Zones)
                if (hz.Level == StarshipBayMap3D.HoldLevel) { holdPosts.Add(hz.X0); holdPosts.Add(hz.X1); }
            foreach (float hb in holdPosts)
                if (hb > StarshipInteriorDeck.AftX + 0.5f && hb < 8.9f)
                    b.Box(MNavy, hb, StarshipBayMap3D.HoldFloorY + StarshipBayMap3D.HoldHeight * 0.5f, 1.2f, 0.08f, StarshipBayMap3D.HoldHeight, 0.06f);   // hold bay posts
            // HGW-189: seal both aft and forward hold bulkheads so no Mars exterior leaks through.
            {
                float hy = StarshipBayMap3D.HoldFloorY;
                float hh = lo - hy;
                float hwAft = StarshipInteriorDeck.WidthAt(StarshipInteriorDeck.AftX, hy + hh * 0.5f) + 0.6f;
                b.Box(MPanel, StarshipInteriorDeck.AftX, hy + hh * 0.5f, 0f, 0.24f, hh + 0.2f, hwAft * 2f);
                b.Box(MNavy, StarshipInteriorDeck.AftX + 0.14f, hy + hh * 0.5f, 0f, 0.06f, hh - 0.3f, 1.35f);
                b.Box(MHazard, StarshipInteriorDeck.AftX + 0.16f, hy + 0.12f, 0f, 0.04f, 0.10f, hwAft * 1.4f);
                float hwFwd = StarshipInteriorDeck.WidthAt(9f, hy + hh * 0.5f) + 0.6f;
                b.Box(MPanel, 9f, hy + hh * 0.5f, 0f, 0.24f, hh + 0.2f, hwFwd * 2f);
                b.Box(MNavy, 8.86f, hy + hh * 0.5f, 0f, 0.06f, hh - 0.35f, 1.25f);
                b.Box(MStrip, 8.83f, hy + hh - 0.35f, 0f, 0.03f, 0.06f, 0.95f);
                b.Box(MHazard, 8.84f, hy + 0.12f, 0f, 0.04f, 0.10f, hwFwd * 1.3f);
                // Hold center corridor runner & overhead strip lights
                b.Box(MNavy, (StarshipInteriorDeck.AftX + 9f) * 0.5f, hy + 0.005f, 0f, 9f - StarshipInteriorDeck.AftX - 0.4f, 0.01f, 0.50f);
                for (float lx = StarshipInteriorDeck.AftX + 2f; lx < 8f; lx += 3.5f)
                    b.Box(MStrip, lx, lo - 0.24f, 0f, 1.1f, 0.04f, 0.12f);
            }
            BuildHoldHatch(b, lo);
            BuildHoldLockers(b);
            BuildHoldFurnishings(b, near: false);
            // Forward bulkhead of the lower deck.
            float hwF = StarshipInteriorDeck.WidthAt(StarshipInteriorDeck.LowerEndX, lo + 1f) + 0.3f;
            float fwdH = StarshipInteriorDeck.DeckGap - 0.2f;
            b.Box(MPanel, StarshipInteriorDeck.LowerEndX, lo + fwdH * 0.5f, 0f, 0.2f, fwdH, hwF * 2f);
            // The stair: a ramp of treads with side rails, under the deck well.
            float tx = StarshipInteriorDeck.RampTopX, bx2 = StarshipInteriorDeck.RampBottomX;
            b.Slope(MFloor, bx2, lo, tx, up, StarshipInteriorDeck.BandLo, StarshipInteriorDeck.BandHi, 0.15f);
            for (int s = 1; s < 14; s++)
            {
                float f = s / 14f, x = Mathf.Lerp(bx2, tx, f), y = Mathf.Lerp(lo, up, f);
                b.Box(MHazard, x, y + 0.01f, (StarshipInteriorDeck.BandLo + StarshipInteriorDeck.BandHi) * 0.5f, 0.06f, 0.03f, StarshipInteriorDeck.BandHi - StarshipInteriorDeck.BandLo);
            }
            foreach (float z in new[] { StarshipInteriorDeck.BandLo - 0.04f, StarshipInteriorDeck.BandHi + 0.04f })
            {
                b.Slope(MNavy, bx2, lo + 0.95f, tx, up + 0.95f, z - 0.03f, z + 0.03f, 0.06f);
                b.Box(MNavy, bx2, lo + 0.48f, z, 0.06f, 0.95f, 0.06f);
                b.Box(MNavy, tx, up + 0.48f, z, 0.06f, 0.95f, 0.06f);
            }
        }

        /// <param name="near">HGW-184: building the near side with a mirrored builder; items that already sit on the centre line, the
        /// flight deck (already symmetric), the stair hall (stair and hatch on the far side) and the airlock's outer hatch are skipped.</param>
        void BuildRoom(Builder b, StarshipInteriorDeck.RoomSpec spec, bool near = false)
        {
            var r = spec.Room;
            if (near && (r == StarshipRoom.Cockpit || r == StarshipRoom.StairHall)) return;
            float x0 = spec.X0, x1 = spec.X1, cx = (x0 + x1) * 0.5f, len = x1 - x0;
            float hw = StarshipInteriorDeck.RoomHalfWidth(r);
            float y = StarshipInteriorDeck.DeckY(spec.Deck);
            float ceil = spec.Deck == 0 ? StarshipInteriorDeck.DeckGap - 0.25f : 2.5f;
            // Warm light strip along the far wall at ceiling height, following the hull.
            if (r != StarshipRoom.Cockpit)
                b.Box(MStrip, cx, y + ceil - 0.1f, StarshipInteriorDeck.WidthAt(cx, y + ceil) - 0.1f, len - 0.6f, 0.08f, 0.08f);
            switch (r)
            {
                case StarshipRoom.Galley:
                    b.Box(MWhite, cx - 0.4f, y + 0.45f, hw - 0.35f, len - 1.8f, 0.9f, 0.6f);
                    b.Box(MNavy, cx - 0.4f, y + 0.92f, hw - 0.35f, len - 1.7f, 0.05f, 0.66f);
                    b.Box(MWhite, x1 - 0.9f, y + 0.95f, hw - 0.4f, 0.8f, 1.9f, 0.6f);
                    b.Box(MScreen, x1 - 0.9f, y + 1.35f, hw - 0.71f, 0.5f, 0.35f, 0.03f);
                    b.Box(MCushion, x1 - 0.9f, y + 0.95f, hw - 0.71f, 0.3f, 0.12f, 0.03f);
                    if (near) break; // HGW-184: mirrored counter and fridge only; the mess table and benches stand in the middle
                    b.Box(MWhite, cx, y + 0.74f, 0.35f, 3.2f, 0.07f, 0.75f);
                    b.Box(MNavy, cx - 1.2f, y + 0.36f, 0.35f, 0.12f, 0.72f, 0.12f);
                    b.Box(MNavy, cx + 1.2f, y + 0.36f, 0.35f, 0.12f, 0.72f, 0.12f);
                    b.Box(MCushion, cx, y + 0.40f, StarshipFurniture.GalleyBenchFarZ, 3.2f, 0.46f, 0.35f);   // benches raised so seated torsos clear the table
                    b.Box(MCushion, cx, y + 0.40f, StarshipFurniture.GalleyBenchNearZ, 3.2f, 0.46f, 0.35f);
                    break;
                case StarshipRoom.Lounge:
                {
                    // HGW-184: the near side gets its own (shorter) sofa, coffee table, wall display and TV further aft; the two
                    // sets face each other across the centre aisle (the main set's TV already stands on the near side).
                    float sx = near ? StarshipFurniture.LoungeNearSofaX : StarshipFurniture.LoungeSofaX;
                    float sl = near ? 3.2f : 4.2f;
                    b.Box(MCushion, sx, y + 0.22f, hw - 0.45f, sl, 0.44f, 0.8f);
                    b.Box(MCushion, sx, y + 0.65f, hw - 0.12f, sl, 0.5f, 0.2f);
                    b.Box(MCushion, sx - sl * 0.5f - 0.1f, y + 0.4f, hw - 0.45f, 0.2f, 0.4f, 0.8f);
                    b.Box(MNavy, sx, y + 0.3f, 0.35f, 1.4f, 0.08f, 0.6f);
                    b.Box(MNavy, sx, y + 1.55f, hw + 0.02f, sl + 0.2f, 1.0f, 0.04f);
                    b.Box(MScreen, sx, y + 1.55f, hw - 0.01f, sl - 0.1f, 0.85f, 0.04f);       // colony viewport display
                    // Brian t811u: the reading-nook couch by the stairwell looked like it floated; removed.
                    // Colony TV on a low stand across from the sofa (PK 42D v3: the sofa sitters face it).
                    float tz = StarshipFurniture.TvSpot.z;
                    b.Box(MNavy, sx, y + 0.25f, tz, 1.3f, 0.5f, 0.35f);
                    b.Box(MNavy, sx, y + 1.0f, tz, 2.0f, 1.0f, 0.08f);
                    b.Box(MScreen, sx, y + 1.0f, tz + 0.05f, 1.85f, 0.88f, 0.03f);
                    break;
                }
                case StarshipRoom.Bunks:
                    for (int k = 0; k < 4; k++)
                    {
                        float bxx = x0 + 1.3f + k * 2.15f;
                        float wz = StarshipInteriorDeck.WidthAt(bxx, y + 0.5f);
                        for (int lv = 0; lv < 2; lv++)
                        {
                            float by = y + 0.3f + lv * 1.0f;
                            float zz = StarshipFurniture.BerthZ(bxx, y, by); // berths follow the curved wall (shared with the seat table)
                            b.Box(MWhite, bxx, by, zz, 1.95f, 0.22f, 0.9f);
                            b.Box(MNavy, bxx + 0.1f, by + 0.15f, zz, 1.65f, 0.1f, 0.85f);
                            b.Box(MWhite, bxx - 0.75f, by + 0.17f, zz, 0.3f, 0.12f, 0.6f);
                            b.Box(MStrip, bxx - 0.6f, by + 0.75f, zz + 0.4f, 0.25f, 0.06f, 0.05f);   // reading light
                        }
                        b.Box(MPanel, bxx + 1.05f, y + 0.95f, wz - 0.6f, 0.08f, 1.9f, 0.95f);
                    }
                    break;
                case StarshipRoom.RestBay:
                    for (int k = 0; k < 2; k++)
                    {
                        float bxx = x0 + 1.3f + k * 2.2f;
                        b.Box(MWhite, bxx, y + 0.3f, hw - 0.55f, 1.9f, 0.6f, 0.8f);
                        b.Box(MPanel, bxx, y + 0.63f, hw - 0.55f, 1.8f, 0.08f, 0.75f);
                        b.Box(MWhite, bxx - 0.7f, y + 0.7f, hw - 0.55f, 0.35f, 0.1f, 0.55f);
                    }
                    b.Box(MNavy, x1 - 0.9f, y + 1.45f, hw - 0.1f, 0.9f, 0.6f, 0.06f);        // wall diagnostic monitor
                    b.Box(MScreen, x1 - 0.9f, y + 1.45f, hw - 0.14f, 0.8f, 0.5f, 0.04f);
                    b.Box(MRed, cx, y + 1.95f, hw - 0.05f, 0.7f, 0.2f, 0.03f);
                    b.Box(MRed, cx, y + 1.95f, hw - 0.05f, 0.2f, 0.7f, 0.03f);
                    break;
                case StarshipRoom.Hydroponics:
                    // PK 42D v4: the two racks are now live modules drawn per bay (StarshipBayModules3D) from the colony
                    // state: kit, scaffolding while fitting, then one more grow tier per Mk level. Only the divider stays.
                    b.Box(MNavy, -18f, y + 1.0f, hw - 0.6f, 0.08f, 2.0f, 1.2f);
                    if (!near) break;
                    // HGW-184: near side of the farm: nutrient and water tanks with their feed line, a potting bench and a
                    // nutrient monitor (the grow racks themselves stay the buildable far-side bays).
                    foreach (float tkx in new[] { -20.3f, -19.3f })
                    {
                        b.Box(MTank, tkx, y + 0.9f, hw - 0.55f, 0.8f, 1.8f, 0.8f);
                        b.Box(MNavy, tkx, y + 0.03f, hw - 0.55f, 0.9f, 0.06f, 0.9f);
                        b.Box(MHazard, tkx, y + 1.5f, hw - 0.96f, 0.5f, 0.08f, 0.02f);
                    }
                    b.Box(MRib, -19.8f, y + 1.9f, hw - 0.55f, 1.3f, 0.1f, 0.1f);                 // feed manifold
                    b.Box(MRib, -16.7f, y + 1.9f, hw - 0.25f, 4.9f, 0.08f, 0.08f);               // feed line along the wall
                    b.Box(MWhite, -16.4f, y + 0.9f, hw - 0.5f, 2.2f, 0.06f, 0.7f);               // potting bench
                    b.Box(MNavy, -16.4f, y + 0.3f, hw - 0.5f, 2.0f, 0.04f, 0.6f);
                    b.Box(MNavy, -17.4f, y + 0.45f, hw - 0.5f, 0.08f, 0.9f, 0.6f);
                    b.Box(MNavy, -15.4f, y + 0.45f, hw - 0.5f, 0.08f, 0.9f, 0.6f);
                    b.Box(MNavy, -16.4f, y + 1.5f, hw - 0.08f, 1.1f, 0.65f, 0.04f);              // nutrient monitor
                    b.Box(MScreen, -16.4f, y + 1.5f, hw - 0.11f, 1.0f, 0.55f, 0.04f);
                    break;
                case (StarshipRoom)(-1):
                    for (int t = 0; t < 3; t++)
                    {
                        float ty = y + 0.35f + t * 0.72f;
                        float zz = StarshipInteriorDeck.WidthAt(cx, ty + 0.3f) - 0.5f;
                        b.Box(MWhite, cx, ty, zz, len - 1.0f, 0.1f, 0.75f);
                        b.Box(MPlant, cx, ty + 0.15f, zz, len - 1.2f, 0.2f, 0.6f);
                        b.Box(MGrow, cx, ty + 0.58f, zz, len - 1.0f, 0.04f, 0.5f);
                        b.Box(MStrip, cx, ty + 0.6f, zz - 0.3f, len - 1.0f, 0.03f, 0.05f);
                    }
                    for (int t = 0; t < 2; t++)
                    {
                        float ty = y + 0.45f + t * 0.7f;
                        b.Box(MWhite, cx, ty, 0.35f, 2.4f, 0.08f, 0.5f);
                        b.Box(MPlant, cx, ty + 0.13f, 0.35f, 2.2f, 0.18f, 0.42f);
                        b.Box(MGrow, cx, ty + 0.55f, 0.35f, 2.4f, 0.03f, 0.4f);
                    }
                    b.Box(MNavy, cx - 1.25f, y + 0.8f, 0.35f, 0.08f, 1.6f, 0.08f);
                    b.Box(MNavy, cx + 1.25f, y + 0.8f, 0.35f, 0.08f, 1.6f, 0.08f);
                    break;
                case StarshipRoom.Airlock:
                    for (int k = 0; k < 4; k++)
                    {
                        if (near && (k == 1 || k == 2)) continue; // HGW-184: near wall keeps the inner hatch clear
                        float lx = x0 + 0.9f + k * 1.4f;
                        b.Box(MNavy, lx, y + 1.05f, hw - 0.3f, 1.25f, 2.1f, 0.5f);
                        b.Box(MWhite, lx, y + 1.25f, hw - 0.62f, 0.55f, 1.3f, 0.25f);          // EVA suits on the racks
                        b.Box(MWhite, lx, y + 2.0f, hw - 0.62f, 0.32f, 0.3f, 0.3f);            // helmets
                    }
                    if (near) break;
                    // Inner pressure hatch up to the outer airlock, with steps.
                    float nz = -hw + 0.25f;
                    for (int s = 0; s < 4; s++) b.Box(MRib, 0f, y + 0.2f + s * 0.4f, nz + 0.35f - s * 0.12f, 1.4f, 0.12f, 0.5f);
                    b.Box(MHazard, 0f, y + 1.8f, nz - 0.1f, 1.6f, 0.1f, 0.1f);
                    b.Box(MHazard, -0.75f, y + 1.3f, nz - 0.1f, 0.1f, 1.1f, 0.1f);
                    b.Box(MHazard, 0.75f, y + 1.3f, nz - 0.1f, 0.1f, 1.1f, 0.1f);
                    for (int k = 0; k < 6; k++)
                        b.Box(k % 2 == 0 ? MHazard : MFloor, x0 + 0.6f + k * 0.95f, y + 0.012f, StarshipInteriorDeck.HatchEntryZ - 0.5f, 0.95f, 0.02f, 0.3f);
                    break;
                case StarshipRoom.StairHall:
                    b.Box(MNavy, -8.2f, y + 1.0f, -1.6f, 0.6f, 2.0f, 0.5f);                       // service cabinets
                    b.Box(MScreen, -8.2f, y + 1.3f, -1.34f, 0.4f, 0.3f, 0.02f);
                    break;
                case StarshipRoom.Cockpit:
                {
                    // Panoramic glazing wrapped round the nose, a wrap-around console, three flight chairs facing forward.
                    for (int k = 0; k < 7; k++)
                    {
                        float gx = 8.2f + k * 0.55f;
                        if (gx > StarshipInteriorDeck.UpperEndX - 0.3f) break;
                        float wz = StarshipInteriorDeck.WidthAt(gx, y + 1.4f);
                        if (wz < 0.3f) break;
                        b.Box(MGlass, gx, y + 1.45f, wz - 0.02f, 0.5f, 0.75f, 0.04f);
                        b.Box(MNavy, gx + 0.27f, y + 1.45f, wz - 0.03f, 0.06f, 0.85f, 0.06f);
                    }
                    float fx = StarshipInteriorDeck.UpperEndX, fw = StarshipInteriorDeck.WidthAt(fx, y + 1.4f);
                    b.Box(MGlass, fx, y + 1.45f, 0f, 0.05f, 0.9f, fw * 2f - 0.1f);              // forward windows
                    b.Box(MNavy, fx, y + 1.95f, 0f, 0.08f, 0.1f, fw * 2f);
                    b.Box(MNavy, fx, y + 0.95f, 0f, 0.08f, 0.1f, fw * 2f);
                    for (int k = -2; k <= 2; k++)
                    {
                        float cz = k * 0.62f, cxk = 8.9f - Mathf.Abs(k) * 0.35f;
                        b.Box(MNavy, cxk, y + 0.45f, cz, 0.7f, 0.9f, 0.6f);                     // console body
                        b.Box(MScreen, cxk - 0.2f, y + 0.95f, cz, 0.35f, 0.04f, 0.5f);          // glowing nav screens
                        b.Box(MStrip, cxk - 0.37f, y + 0.85f, cz, 0.03f, 0.05f, 0.5f);
                    }
                    b.Box(MNavy, 8.2f, y + 2.1f, 0f, 1.6f, 0.08f, 1.8f);                        // overhead switch panel
                    b.Box(MScreen, 8.2f, y + 2.05f, 0f, 1.4f, 0.03f, 1.5f);
                    for (int k = -1; k <= 1; k++)
                    {
                        float sz = k * 1.05f, sxk = 7.6f;
                        b.Box(MNavy, sxk, y + 0.25f, sz, 0.12f, 0.5f, 0.12f);
                        b.Box(MCushion, sxk, y + 0.52f, sz, 0.55f, 0.12f, 0.55f);
                        b.Box(MCushion, sxk - 0.27f, y + 0.95f, sz, 0.1f, 0.8f, 0.55f);
                        b.Box(MNavy, sxk - 0.27f, y + 1.42f, sz, 0.12f, 0.2f, 0.35f);
                    }
                    break;
                }
            }
        }

        static Material ceilingStripMat;

        static Material CeilingStripMat()
        {
            if (ceilingStripMat != null) return ceilingStripMat;
            var sh = Shader.Find("HDRP/Lit") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            ceilingStripMat = new Material(sh) { name = "StarshipCeilingLightStrip", enableInstancing = true };
            var warm = new Color(1f, 0.88f, 0.70f);
            if (ceilingStripMat.HasProperty("_BaseColor")) ceilingStripMat.SetColor("_BaseColor", warm);
            if (ceilingStripMat.HasProperty("_Color")) ceilingStripMat.SetColor("_Color", warm);
            ceilingStripMat.EnableKeyword("_EMISSION");
            // HGW-416: subtle warm cabin fixture glow without blinding daytime white bloom in HDRP.
            if (ceilingStripMat.HasProperty("_EmissiveColor")) ceilingStripMat.SetColor("_EmissiveColor", warm * 2.4f);
            if (ceilingStripMat.HasProperty("_EmissiveExposureWeight")) ceilingStripMat.SetFloat("_EmissiveExposureWeight", 0.92f);
            ceilingStripMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            return ceilingStripMat;
        }

        void AddLight(StarshipInteriorDeck.RoomSpec spec, bool near = false)
        {
            if (spec.Room == StarshipRoom.StairHall) return;
            if (near && spec.Room == StarshipRoom.Cockpit) return;
            var parent = near ? (spec.Deck == 1 ? nearUpper.transform : nearLower.transform) : spec.Deck == 1 ? upperGeo.transform : geo.transform;
            var go = new GameObject((near ? "LightNear_" : "Light_") + spec.Room);
            // HGW-184: near-side lights live with the near-side rooms (first person only), so the cutaway lighting is unchanged.
            go.transform.SetParent(parent, false);
            float cx = spec.Room == StarshipRoom.Lounge ? (near ? StarshipFurniture.LoungeNearSofaX : -1f) : spec.Room == StarshipRoom.Cockpit ? 7.1f : (spec.X0 + spec.X1) * 0.5f;
            float y = StarshipInteriorDeck.DeckY(spec.Deck);
            float z = (near ? -0.6f : 0.6f) * Far;
            go.transform.localPosition = new Vector3(cx, y + 2.15f, z);
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = spec.Room == StarshipRoom.Hydroponics ? new Color(1f, 0.78f, 0.94f)
                : spec.Room == StarshipRoom.Cockpit ? new Color(0.80f, 0.90f, 1f) : new Color(1f, 0.85f, 0.65f);
            l.range = (spec.Room == StarshipRoom.Lounge ? 11.5f : 9.0f) * StarshipCommandPostMesh.WorldPerMeter;
            // HGW-416: soft warm cabin illumination at night, dimmed in daytime so Med Bay / Hydroponics never blow out white.
            float nightIntensity = spec.Room == StarshipRoom.Lounge ? 4200f : 3000f;
            l.intensity = nightIntensity * 0.25f;
            l.shadows = LightShadows.None;
            var hd = go.AddComponent<HDAdditionalLightData>();
            hd.EnableShadows(false);
            var dimmer = go.AddComponent<StarshipCabinLightDimmer>();
            dimmer.Configure(l, nightIntensity);

            // Warm emissive ceiling fixture strip so cabin lighting reads visually at night.
            var strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            strip.name = (near ? "CeilingStripNear_" : "CeilingStrip_") + spec.Room;
            var col = strip.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            strip.transform.SetParent(parent, false);
            float span = Mathf.Clamp((spec.X1 - spec.X0) * 0.45f, 0.9f, 2.8f);
            strip.transform.localPosition = new Vector3(cx, y + 2.34f, z);
            strip.transform.localScale = new Vector3(span, 0.045f, 0.16f);
            var mr = strip.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = CeilingStripMat();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }
    }

    /// <summary>HGW-416: smoothly dims Starship cabin point lights during daylight so interiors never bloom white.</summary>
    public sealed class StarshipCabinLightDimmer : MonoBehaviour
    {
        Light target;
        float nightIntensity = 3000f;
        float nextUpdate;

        public void Configure(Light light, float nightLm)
        {
            target = light;
            nightIntensity = nightLm;
            Apply();
        }

        void Update()
        {
            if (Time.unscaledTime < nextUpdate) return;
            nextUpdate = Time.unscaledTime + 0.5f;
            Apply();
        }

        void Apply()
        {
            if (target == null) return;
            float hour = 10f;
            var clk = MainGameTimeLapse.Instance;
            if (clk != null) hour = clk.HourOfDay;
            // Daytime (07:00-17:00): soft 0.18x fill; Night (19:30-04:30): cozy 1.0x warm cabin glow.
            float nightFactor;
            if (hour >= 7.5f && hour <= 16.5f) nightFactor = 0.18f;
            else if (hour >= 19.5f || hour <= 4.5f) nightFactor = 1.0f;
            else if (hour > 16.5f && hour < 19.5f) nightFactor = Mathf.Lerp(0.18f, 1.0f, (hour - 16.5f) / 3f);
            else nightFactor = Mathf.Lerp(1.0f, 0.18f, (hour - 4.5f) / 3f);
            target.intensity = nightIntensity * nightFactor;
        }
    }
}
