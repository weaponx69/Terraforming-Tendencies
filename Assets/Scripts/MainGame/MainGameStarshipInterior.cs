using System.Collections.Generic;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using UnityEngine;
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
        public const float LowerY = StarshipCommandPostMesh.AxisY - 2.2f;    // 2.55 m
        public const float UpperY = LowerY + 2.8f;                           // 5.35 m
        public const float DeckGap = UpperY - LowerY;
        public const float HeadClear = 1.85f;
        public const float WallInset = 0.45f;
        public const float BulkheadHalf = 0.12f;
        public const float BulkheadNearZ = -0.9f;   // bulkhead walls stop here; nearer is the doorway / corridor
        public const float CorridorZ = -1.9f;
        public const float BodyRadius = 0.3f;
        public const int SlotsPerRoom = 6;
        public const float AftX = -21f;            // aft pressure bulkhead (propellant tank dome behind it)
        public const float LowerEndX = 9.5f;
        public const float UpperEndX = 13.5f;      // flight deck runs up into the nosecone
        // Stair ramp (far half): bottom on the lower deck, top on the upper deck.
        public const float RampTopX = -9.2f, RampBottomX = -4.2f, BandLo = 0.5f, BandHi = 1.7f;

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

        public static Vector3 Entry(float far) => new Vector3(0f, LowerY, CorridorZ * far);

        public static Vector3 Slot(StarshipRoom r, int slot, float far)
        {
            var s = Spec(r);
            float y = DeckY(s.Deck);
            int k = Mathf.Max(0, slot) % SlotsPerRoom, lap = Mathf.Max(0, slot) / SlotsPerRoom;
            float x, z;
            if (r == StarshipRoom.Cockpit)
            {
                x = k < 3 ? 10.3f : 8.2f;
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
            Vector3 s;
            if (InRampX(m.x) && InBand(zf) && m.y > LowerY + 0.05f && m.y < UpperY - 0.05f) s = new Vector3(m.x, RampY(m.x), m.z);
            else s = new Vector3(m.x, DeckAtY(m.y) == 0 ? LowerY : UpperY, m.z);
            return Clamp(s, s, far);
        }

        /// <summary>One walking step from <paramref name="from"/> toward <paramref name="to"/>, kept on decks, stair, hull and doorways.</summary>
        public static Vector3 Clamp(Vector3 from, Vector3 to, float far)
        {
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
            return DeckClamp(x, z, lvl, from.x, far);
        }

        static Vector3 DeckClamp(float x, float zf, int deck, float fromX, float far)
        {
            x = Mathf.Clamp(x, AftX + 0.15f + BodyRadius, DeckXMax(deck) - (deck == 0 ? 0.15f + BodyRadius : 0f));
            float hw = Mathf.Max(0.4f, Mathf.Min(HalfWidthAt(x - BodyRadius, deck), HalfWidthAt(x + BodyRadius, deck)) - BodyRadius);
            if (deck == 1)
                while (hw <= 0.41f && x > 5f) { x -= 0.05f; hw = Mathf.Min(HalfWidthAt(x - BodyRadius, 1), HalfWidthAt(x + BodyRadius, 1)) - BodyRadius; }
            hw = Mathf.Max(0.4f, hw);
            zf = Mathf.Clamp(zf, -hw, hw);
            if (zf > BulkheadNearZ - BodyRadius)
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
        static float nextEnsure;

        Transform cp;
        Renderer hull;
        Material[] hullMats, hullCutMats;
        GameObject geo, upperGeo;
        MeshFilter mf, mfUpper;
        bool upperShown = true;
        bool open;
        float nextSide;
        public float Far { get; private set; } = 1f;
        public int Version { get; private set; }
        public Transform Root => transform;
        /// <summary>PK 42D v4: parent for lower-deck and hold props (on while the cutaway is open).</summary>
        public Transform LowerRoot => geo != null ? geo.transform : transform;
        /// <summary>PK 42D v4: parent for upper-deck props (lifts away with the upper deck).</summary>
        public Transform UpperRoot => upperGeo != null ? upperGeo.transform : LowerRoot;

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
            if (StarshipInteriorDeck.Level(a) == 2 && !(a.x >= StarshipInteriorDeck.RampTopX - 0.01f && a.x <= StarshipInteriorDeck.RampBottomX + 0.01f))
                a = StarshipInteriorDeck.Clamp(a, Far);
            if (StarshipInteriorDeck.Level(a) != 2 && StarshipInteriorDeck.Level(a) != StarshipInteriorDeck.DeckAtY(a.y)) a = StarshipInteriorDeck.Clamp(a, Far);
            b.y = a.y;
            return ToWorld(StarshipInteriorDeck.Clamp(a, b, Far)) + Vector3.up * lift;
        }

        public static bool OpenCutaway(bool bySpectate)
        {
            var me = Ensure();
            if (me == null) return false;
            me.PickSide();
            if (!me.open) OpenedBySpectate = bySpectate;
            else if (!bySpectate) OpenedBySpectate = false;
            me.SetOpen(true);
            if (bySpectate) HoldSide = true;
            return true;
        }

        public static void CloseCutaway()
        {
            OpenedBySpectate = false;
            if (Current != null) Current.SetOpen(false);
        }

        void SetOpen(bool on)
        {
            open = on;
            if (!on) { HoldSide = false; upperShown = true; SnapUpperDeckLift(); }
            if (geo != null && geo.activeSelf != on) geo.SetActive(on);
            if (hull == null) return;
            if (hullMats == null) BuildHullCut();
            if (hullCutMats != null) hull.sharedMaterials = on ? hullCutMats : hullMats;
            else hull.enabled = !on;
        }

        /// <summary>Hull materials with the skin (steel, tiles, seams, ports, flaps) swapped for an invisible one.</summary>
        void BuildHullCut()
        {
            hullMats = hull.sharedMaterials;
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) return;
            var clear = new Material(sh) { name = "HullCutawayClear" };
            clear.SetFloat("_Surface", 1f);
            clear.SetFloat("_Blend", 0f);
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

        void Update()
        {
            TickUpperDeckLift(Time.unscaledDeltaTime);
            if (!open || Time.unscaledTime < nextSide) return;
            nextSide = Time.unscaledTime + 0.5f;
            PickSide();
        }

        void OnDestroy()
        {
            if (Current == this) { Current = null; OpenedBySpectate = false; }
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
            Shader lit = baseMat != null ? baseMat.shader : Shader.Find("Universal Render Pipeline/Lit");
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
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
            if (emission.maxColorComponent > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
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

        const float CutLo = -104f, CutHi = 52f;   // t565u: near-side skin stops just under the hold floor so the Crew Quarters in the hold show in the cutaway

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
            }
            else
            {
                for (int i = geo.transform.childCount - 1; i >= 0; i--)
                    if (geo.transform.GetChild(i).gameObject != upperGeo) Destroy(geo.transform.GetChild(i).gameObject);
                for (int i = upperGeo.transform.childCount - 1; i >= 0; i--) Destroy(upperGeo.transform.GetChild(i).gameObject);
            }
            var b = new Builder(MatCount) { Far = Far };
            var bu = new Builder(MatCount) { Far = Far };
            BuildShell(b);
            BuildTank(b);
            BuildDecks(b, bu);
            foreach (var spec in StarshipInteriorDeck.Rooms) BuildRoom(spec.Deck == 1 ? bu : b, spec);
            mf.sharedMesh = ToMesh(mf.sharedMesh, b, "StarshipInterior3D");
            mfUpper.sharedMesh = ToMesh(mfUpper.sharedMesh, bu, "StarshipInterior3D_Upper");
            foreach (var spec in StarshipInteriorDeck.Rooms) AddLight(spec);
            SetOpen(open);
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
            if (me == null || me.upperShown == on) return;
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
                return;
            }
            if (!upperGeo.activeSelf) upperGeo.SetActive(true);
            upperLift = Mathf.MoveTowards(upperLift, want, Mathf.Max(0f, dt) / UpperDeckLiftSeconds);
            float e = upperLift * upperLift * (3f - 2f * upperLift);
            upperGeo.transform.localPosition = new Vector3(0f, e * UpperDeckLiftMeters, 0f);
            if (upperLift >= 1f) upperGeo.SetActive(false);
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
                B.Box(MPanel, StarshipInteriorDeck.AftX, y + 1.35f, 0f, 0.2f, 2.7f, hwA * 2f);
                // Room bulkheads with framed doorways on the corridor side.
                foreach (float bx in StarshipInteriorDeck.Bulkheads(deck))
                {
                    float hw = StarshipInteriorDeck.WidthAt(bx, y + 1f) + 0.3f, zn = StarshipInteriorDeck.BulkheadNearZ, h = deck == 0 ? 2.6f : 2.4f;
                    B.Box(MPanel, bx, y + h * 0.5f, (zn + hw) * 0.5f, StarshipInteriorDeck.BulkheadHalf * 2f, h, hw - zn);
                    B.Box(MNavy, bx, y + h * 0.5f, zn, 0.32f, h, 0.2f);                              // door post
                    B.Box(MNavy, bx, y + 2.15f, (zn - hw) * 0.5f, 0.32f, 0.16f, hw + zn);           // door head
                    B.Box(MStrip, bx, y + 2.05f, (zn - hw) * 0.5f, 0.34f, 0.05f, (hw + zn) * 0.8f);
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
                    b.Box(MNavy, hb, StarshipBayMap3D.HoldFloorY + 0.65f, 1.2f, 0.08f, 1.3f, 0.06f);   // hold bay posts
            // Forward bulkhead of the lower deck.
            float hwF = StarshipInteriorDeck.WidthAt(StarshipInteriorDeck.LowerEndX, lo + 1f) + 0.3f;
            b.Box(MPanel, StarshipInteriorDeck.LowerEndX, lo + 1.35f, 0f, 0.2f, 2.7f, hwF * 2f);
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

        void BuildRoom(Builder b, StarshipInteriorDeck.RoomSpec spec)
        {
            var r = spec.Room;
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
                    b.Box(MWhite, cx, y + 0.74f, 0.35f, 3.2f, 0.07f, 0.75f);
                    b.Box(MNavy, cx - 1.2f, y + 0.36f, 0.35f, 0.12f, 0.72f, 0.12f);
                    b.Box(MNavy, cx + 1.2f, y + 0.36f, 0.35f, 0.12f, 0.72f, 0.12f);
                    b.Box(MCushion, cx, y + 0.23f, StarshipFurniture.GalleyBenchFarZ, 3.2f, 0.12f, 0.35f);   // benches
                    b.Box(MCushion, cx, y + 0.23f, StarshipFurniture.GalleyBenchNearZ, 3.2f, 0.12f, 0.35f);
                    break;
                case StarshipRoom.Lounge:
                {
                    float sx = StarshipFurniture.LoungeSofaX;
                    b.Box(MCushion, sx, y + 0.22f, hw - 0.45f, 4.2f, 0.44f, 0.8f);
                    b.Box(MCushion, sx, y + 0.65f, hw - 0.12f, 4.2f, 0.5f, 0.2f);
                    b.Box(MCushion, sx - 2.2f, y + 0.4f, hw - 0.45f, 0.2f, 0.4f, 0.8f);
                    b.Box(MNavy, sx, y + 0.3f, 0.35f, 1.4f, 0.08f, 0.6f);
                    b.Box(MNavy, sx, y + 1.55f, hw + 0.02f, 4.4f, 1.0f, 0.04f);
                    b.Box(MScreen, sx, y + 1.55f, hw - 0.01f, 4.1f, 0.85f, 0.04f);       // colony viewport display
                    b.Box(MCushion, -7f, y + 0.22f, hw - 0.45f, 2.6f, 0.44f, 0.8f);     // reading nook by the stair
                    b.Box(MCushion, -7f, y + 0.6f, hw - 0.12f, 2.6f, 0.4f, 0.2f);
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
                        float lx = x0 + 0.9f + k * 1.4f;
                        b.Box(MNavy, lx, y + 1.05f, hw - 0.3f, 1.25f, 2.1f, 0.5f);
                        b.Box(MWhite, lx, y + 1.25f, hw - 0.62f, 0.55f, 1.3f, 0.25f);          // EVA suits on the racks
                        b.Box(MWhite, lx, y + 2.0f, hw - 0.62f, 0.32f, 0.3f, 0.3f);            // helmets
                    }
                    // Inner pressure hatch up to the outer airlock, with steps.
                    float nz = -hw + 0.25f;
                    for (int s = 0; s < 4; s++) b.Box(MRib, 0f, y + 0.2f + s * 0.4f, nz + 0.35f - s * 0.12f, 1.4f, 0.12f, 0.5f);
                    b.Box(MHazard, 0f, y + 1.8f, nz - 0.1f, 1.6f, 0.1f, 0.1f);
                    b.Box(MHazard, -0.75f, y + 1.3f, nz - 0.1f, 0.1f, 1.1f, 0.1f);
                    b.Box(MHazard, 0.75f, y + 1.3f, nz - 0.1f, 0.1f, 1.1f, 0.1f);
                    for (int k = 0; k < 6; k++)
                        b.Box(k % 2 == 0 ? MHazard : MFloor, x0 + 0.6f + k * 0.95f, y + 0.012f, StarshipInteriorDeck.CorridorZ - 0.5f, 0.95f, 0.02f, 0.3f);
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
                        float gx = 11.6f + k * 0.55f;
                        float wz = StarshipInteriorDeck.WidthAt(gx, y + 1.4f);
                        if (wz < 0.3f) break;
                        b.Box(MGlass, gx, y + 1.45f, wz - 0.02f, 0.5f, 0.75f, 0.04f);
                        b.Box(MNavy, gx + 0.27f, y + 1.45f, wz - 0.03f, 0.06f, 0.85f, 0.06f);
                    }
                    float fx = 13.7f, fw = StarshipInteriorDeck.WidthAt(fx, y + 1.4f);
                    b.Box(MGlass, fx, y + 1.45f, 0f, 0.05f, 0.9f, fw * 2f - 0.1f);              // forward windows
                    b.Box(MNavy, fx, y + 1.95f, 0f, 0.08f, 0.1f, fw * 2f);
                    b.Box(MNavy, fx, y + 0.95f, 0f, 0.08f, 0.1f, fw * 2f);
                    for (int k = -2; k <= 2; k++)
                    {
                        float cz = k * 0.62f, cxk = 12.3f - Mathf.Abs(k) * 0.35f;
                        b.Box(MNavy, cxk, y + 0.45f, cz, 0.7f, 0.9f, 0.6f);                     // console body
                        b.Box(MScreen, cxk - 0.2f, y + 0.95f, cz, 0.35f, 0.04f, 0.5f);          // glowing nav screens
                        b.Box(MStrip, cxk - 0.37f, y + 0.85f, cz, 0.03f, 0.05f, 0.5f);
                    }
                    b.Box(MNavy, 11.6f, y + 2.25f, 0f, 1.6f, 0.08f, 1.8f);                        // overhead switch panel
                    b.Box(MScreen, 11.6f, y + 2.2f, 0f, 1.4f, 0.03f, 1.5f);
                    for (int k = -1; k <= 1; k++)
                    {
                        float sz = k * 1.05f, sxk = 11.0f;
                        b.Box(MNavy, sxk, y + 0.25f, sz, 0.12f, 0.5f, 0.12f);
                        b.Box(MCushion, sxk, y + 0.52f, sz, 0.55f, 0.12f, 0.55f);
                        b.Box(MCushion, sxk - 0.27f, y + 0.95f, sz, 0.1f, 0.8f, 0.55f);
                        b.Box(MNavy, sxk - 0.27f, y + 1.42f, sz, 0.12f, 0.2f, 0.35f);
                    }
                    break;
                }
            }
        }

        void AddLight(StarshipInteriorDeck.RoomSpec spec)
        {
            if (spec.Room == StarshipRoom.StairHall) return;
            var go = new GameObject("Light_" + spec.Room);
            go.transform.SetParent(spec.Deck == 1 ? upperGeo.transform : geo.transform, false);
            float cx = spec.Room == StarshipRoom.Lounge ? -1f : spec.Room == StarshipRoom.Cockpit ? 10.5f : (spec.X0 + spec.X1) * 0.5f;
            float y = StarshipInteriorDeck.DeckY(spec.Deck);
            go.transform.localPosition = new Vector3(cx, y + 2.1f, 0.6f * Far);
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = spec.Room == StarshipRoom.Hydroponics ? new Color(1f, 0.75f, 0.95f)
                : spec.Room == StarshipRoom.Cockpit ? new Color(0.75f, 0.88f, 1f) : new Color(1f, 0.82f, 0.62f);
            l.range = (spec.Room == StarshipRoom.Lounge ? 9f : 6.5f) * StarshipCommandPostMesh.WorldPerMeter;
            l.intensity = 2.0f;
            l.shadows = LightShadows.None;
        }
    }
}
