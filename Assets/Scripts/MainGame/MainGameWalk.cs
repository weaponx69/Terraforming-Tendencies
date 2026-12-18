using System.Collections.Generic;
using GameDevTV.RTS.Player;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-41 (PK item 36, Brian t116u-t118u): walking is real time, work is colony time.
    /// At 1x a suited colonist walks about 1 m/s (1 m = 0.4 world units), scaled by Time.timeScale for 2x and 4x.
    /// PK item 37 (t122u) replaced the walking clock-hold: the colony clock simply runs (1x = real time) and walks
    /// happen in work hours at 1 m/s of colony time.
    /// </summary>
    public static class MainGameWalk
    {
        /// <summary>World units per metre is 0.4 (a 1.8 m colonist is 0.72 units).</summary>
        public const float MetersPerUnit = 2.5f;
        public const float WalkMetersPerSecond = 1f;
        public const float WalkUnitsPerSecond = WalkMetersPerSecond / MetersPerUnit;

        /// <summary>Centre-to-centre distance of neighbouring hex tiles, in world units.</summary>
        public static float HexUnits => ColonyTileGrid.TileSize * 1.7320508f;

        public static float HexMeters => HexUnits * MetersPerUnit;

        /// <summary>Seconds (at 1x) to walk <paramref name="tiles"/> hexes.</summary>
        public static float SecondsForTiles(float tiles) => tiles * HexUnits / WalkUnitsPerSecond;

        /// <summary>"40 s" / "about 2 min".</summary>
        public static string DurationText(float seconds)
        {
            if (seconds < 90f) return $"{Mathf.Max(1, Mathf.RoundToInt(seconds))} s";
            return $"about {Mathf.Max(2, Mathf.RoundToInt(seconds / 60f))} min";
        }

    }

    /// <summary>XZ-aligned footprint of a finished building (world units), grown by the walker's body radius.</summary>
    public struct WalkFootprint
    {
        public float MinX, MinZ, MaxX, MaxZ;
        public WalkFootprint(Vector3 center, float halfX, float halfZ)
        {
            MinX = center.x - halfX; MaxX = center.x + halfX; MinZ = center.z - halfZ; MaxZ = center.z + halfZ;
        }
        public bool Contains(Vector3 p, float grow = 0f) =>
            p.x > MinX - grow && p.x < MaxX + grow && p.z > MinZ - grow && p.z < MaxZ + grow;
    }

    /// <summary>
    /// PK 42B (Brian t496u-t507u): real floor, slope and obstacle sensing for outdoor walkers. Each frame a walker
    /// probes ahead (a fan of headings round the way it wants to go) and takes the closest heading that keeps it out of
    /// the Starship footprint and finished buildings and off ground steeper than <see cref="SlopeLimitDegrees"/>.
    /// Colonists keep personal space and keep right when they meet, so they sidestep instead of clipping.
    /// The step length is always the walk speed (1 m/s, PK item 36): steering bends the path, never speeds it up.
    /// Pure functions (no scene access) so EditMode tests drive them directly.
    /// </summary>
    public static class MainGameWalkSteering
    {
        /// <summary>Steepest ground a suited colonist walks straight up or down (Apollo EVAs managed about 20-25 degrees).</summary>
        public const float SlopeLimitDegrees = 25f;
        public static readonly float MaxRise = Mathf.Tan(SlopeLimitDegrees * Mathf.Deg2Rad);
        /// <summary>Look-ahead probe: 1.5 m.</summary>
        public const float ProbeUnits = 0.6f;
        /// <summary>Suit half-width (0.4 m): footprints are grown by this.</summary>
        public const float BodyRadiusUnits = 0.16f;
        /// <summary>Personal space centre to centre (0.9 m).</summary>
        public const float SeparationUnits = 0.36f;
        static readonly float[] Fan = { 0f, 22f, 44f, 66f, 88f, 112f, 136f };
        /// <summary>PK 56: rear headings tried only when every forward probe is blocked (boxed in).</summary>
        static readonly float[] RearFan = { 158f, 180f };

        public delegate float GroundFn(Vector3 world);
        public delegate bool BlockedFn(Vector3 world);

        /// <summary>Rise over run between two ground points (same units both ways).</summary>
        public static float Rise(GroundFn ground, Vector3 a, Vector3 b)
        {
            if (ground == null) return 0f;
            float run = new Vector2(b.x - a.x, b.z - a.z).magnitude;
            if (run < 1e-4f) return 0f;
            return Mathf.Abs(ground(b) - ground(a)) / run;
        }

        /// <summary>
        /// Too steep along the probe <paramref name="dir"/>: the ground is sampled at the half-way point and the probe end,
        /// so a chord that dips across a steep patch is caught too. <paramref name="uphillOnly"/> lets a walker already
        /// standing on steep ground step down off it.
        /// </summary>
        static bool SteepAlong(GroundFn ground, Vector3 pos, Vector3 dir, float look, float h0, bool uphillOnly)
        {
            float half = look * 0.5f;
            float h1 = ground(pos + dir * half), h2 = ground(pos + dir * look);
            float lim = MaxRise * half;
            float a = h1 - h0, b = h2 - h1;
            if (uphillOnly) return a > lim || b > lim;
            return Mathf.Abs(a) > lim || Mathf.Abs(b) > lim;
        }

        /// <summary>The ground right here is steeper than the limit (any of four short probes).</summary>
        public static bool OnSteepGround(GroundFn ground, Vector3 pos)
        {
            if (ground == null) return false;
            const float r = 0.15f;
            float h0 = ground(pos), lim = MaxRise * r;
            return Mathf.Abs(ground(pos + new Vector3(r, 0f, 0f)) - h0) > lim || Mathf.Abs(ground(pos - new Vector3(r, 0f, 0f)) - h0) > lim
                || Mathf.Abs(ground(pos + new Vector3(0f, 0f, r)) - h0) > lim || Mathf.Abs(ground(pos - new Vector3(0f, 0f, r)) - h0) > lim;
        }

        /// <summary>
        /// PK 56: distance from an inside point to the nearest edge of the footprint (grown by the body radius);
        /// negative when the point is outside.
        /// </summary>
        static float EdgeDepth(WalkFootprint f, Vector3 p)
        {
            float g = BodyRadiusUnits;
            if (!f.Contains(p, g)) return -1f;
            return Mathf.Min(Mathf.Min(p.x - (f.MinX - g), f.MaxX + g - p.x), Mathf.Min(p.z - (f.MinZ - g), f.MaxZ + g - p.z));
        }

        /// <summary>
        /// PK 56: footprints block unless the walker is entering or leaving that one building.
        /// Goal inside: the walker is going to that building, so it may enter it. Currently inside and goal outside:
        /// the walker may only move toward the nearest way out, so it leaves by the closest wall side instead of
        /// crossing the whole building and coming out the far side.
        /// </summary>
        static bool InFootprints(IReadOnlyList<WalkFootprint> fps, Vector3 p, Vector3 start, Vector3 goal)
        {
            if (fps == null) return false;
            for (int i = 0; i < fps.Count; i++)
            {
                var f = fps[i];
                if (!f.Contains(p, BodyRadiusUnits)) continue;
                if (f.Contains(goal, BodyRadiusUnits)) continue;
                if (f.Contains(start, BodyRadiusUnits) && EdgeDepth(f, p) < EdgeDepth(f, start) - 1e-4f) continue;
                return true;
            }
            return false;
        }

        /// <summary>PK 56: true when <paramref name="p"/> is inside a footprint the walker is not entering (goal outside it).</summary>
        static bool InsideBlocking(IReadOnlyList<WalkFootprint> fps, Vector3 p, Vector3 goal)
        {
            if (fps == null) return false;
            for (int i = 0; i < fps.Count; i++)
                if (fps[i].Contains(p, BodyRadiusUnits) && !fps[i].Contains(goal, BodyRadiusUnits)) return true;
            return false;
        }

        /// <summary>
        /// PK 56: direction out of the building footprint the walker stands in (goal outside it), through its nearest side.
        /// </summary>
        public static bool TryExitDirection(IReadOnlyList<WalkFootprint> fps, Vector3 pos, Vector3 goal, out Vector3 dir)
        {
            dir = Vector3.zero;
            if (fps == null) return false;
            for (int i = 0; i < fps.Count; i++)
            {
                var f = fps[i];
                if (!f.Contains(pos, BodyRadiusUnits) || f.Contains(goal, BodyRadiusUnits)) continue;
                float g = BodyRadiusUnits;
                float dMinX = pos.x - (f.MinX - g), dMaxX = f.MaxX + g - pos.x;
                float dMinZ = pos.z - (f.MinZ - g), dMaxZ = f.MaxZ + g - pos.z;
                float m = Mathf.Min(Mathf.Min(dMinX, dMaxX), Mathf.Min(dMinZ, dMaxZ));
                if (m == dMinX) dir = Vector3.left;
                else if (m == dMaxX) dir = Vector3.right;
                else if (m == dMinZ) dir = Vector3.back;
                else dir = Vector3.forward;
                return true;
            }
            return false;
        }

        /// <summary>
        /// PK 56: direction out of the building footprint that blocks the way straight ahead (nearest side of it),
        /// used when every forward probe is blocked. Falls back to stepping straight back out of the way.
        /// </summary>
        static Vector3 EscapeDirection(IReadOnlyList<WalkFootprint> fps, BlockedFn hull, bool hullOff, Vector3 pos, Vector3 want, Vector3 goal, float look)
        {
            Vector3 ahead = pos + want * look;
            if (fps != null)
                for (int i = 0; i < fps.Count; i++)
                {
                    var f = fps[i];
                    if (!f.Contains(ahead, BodyRadiusUnits) && !f.Contains(pos, BodyRadiusUnits)) continue;
                    if (f.Contains(goal, BodyRadiusUnits)) continue;
                    float g = BodyRadiusUnits;
                    float dMinX = Mathf.Abs(pos.x - (f.MinX - g)), dMaxX = Mathf.Abs(f.MaxX + g - pos.x);
                    float dMinZ = Mathf.Abs(pos.z - (f.MinZ - g)), dMaxZ = Mathf.Abs(f.MaxZ + g - pos.z);
                    float m = Mathf.Min(Mathf.Min(dMinX, dMaxX), Mathf.Min(dMinZ, dMaxZ));
                    Vector3 outDir;
                    if (m == dMinX) outDir = Vector3.left;
                    else if (m == dMaxX) outDir = Vector3.right;
                    else if (m == dMinZ) outDir = Vector3.back;
                    else outDir = Vector3.forward;
                    Vector3 probe = pos + outDir * look;
                    bool outBlocked = InsideBlocking(fps, probe, goal) || (!hullOff && hull != null && hull(probe));
                    if (outBlocked)
                    {
                        float cx = (f.MinX + f.MaxX) * 0.5f, cz = (f.MinZ + f.MaxZ) * 0.5f;
                        outDir = Mathf.Abs(outDir.x) > 0.5f
                            ? (pos.z >= cz ? Vector3.forward : Vector3.back)
                            : (pos.x >= cx ? Vector3.right : Vector3.left);
                    }
                    return outDir;
                }
            return -want; // hull or unknown blocker ahead: back off
        }

        /// <summary>
        /// One frame of walking from <paramref name="pos"/> toward <paramref name="goal"/>, <paramref name="step"/> units long.
        /// <paramref name="hull"/> is the Starship footprint test (ignored while the walker or the goal is inside it, e.g.
        /// at the lift). <paramref name="others"/> are nearby colonists (self excluded). <paramref name="side"/> (+1/-1) is
        /// remembered per walker so it keeps going round an obstacle the same way instead of dithering.
        /// </summary>
        public static Vector3 Step(Vector3 pos, Vector3 goal, float step, GroundFn ground, BlockedFn hull,
            IReadOnlyList<WalkFootprint> footprints, IReadOnlyList<Vector3> others, ref int side)
        {
            Vector3 to = goal - pos;
            to.y = 0f;
            float dist = to.magnitude;
            if (dist <= step || dist < 1e-4f) return goal;
            Vector3 want = to / dist;
            Vector3 right = Vector3.Cross(Vector3.up, want);

            // Personal space and keep-right passing.
            Vector3 push = Vector3.zero;
            if (others != null)
                for (int i = 0; i < others.Count; i++)
                {
                    Vector3 d = pos - others[i];
                    d.y = 0f;
                    float r = d.magnitude;
                    if (r > ProbeUnits * 2f) continue;
                    if (r < SeparationUnits && r > 1e-4f) push += d / r * (SeparationUnits - r) / SeparationUnits * 2f;
                    Vector3 ahead = -d;
                    float fwd = Vector3.Dot(ahead, want);
                    float lat = Vector3.Dot(ahead, right);
                    if (fwd > 0f && fwd < ProbeUnits * 2f && Mathf.Abs(lat) < SeparationUnits)
                        push += right * (1f - fwd / (ProbeUnits * 2f)) * 0.9f; // someone in my way: step to my right
                }
            Vector3 head = want + push;
            head.y = 0f;
            if (head.sqrMagnitude < 1e-6f) head = right;
            head.Normalize();

            bool hullOff = hull == null || hull(pos) || hull(goal);
            float look = Mathf.Min(ProbeUnits, dist);
            bool slopeOn = ground != null && dist > ProbeUnits * 0.75f; // the last stretch to the spot goes straight in
            // side 0: free, try both ways nearest-first. Committed (+1/-1, set when the straight way is blocked): keep going
            // round that way until the straight way opens again, so a walker never dithers at an obstacle's midline.
            int pref = side == 0 ? 1 : side;
            bool committed = side != 0;
            int fanN = Fan.Length;
            Vector3 best = Vector3.zero, flatBest = Vector3.zero;
            bool found = false, flatFound = false;
            float h0 = slopeOn ? ground(pos) : 0f;
            int steepState = -1; // -1 not checked yet, 0 on walkable ground, 1 standing on steep ground
            for (int k = 0; k < fanN * 2 - 1 && !found; k++)
            {
                float ang;
                if (k == 0) ang = 0f;
                else if (committed) ang = k < fanN ? Fan[k] * pref : -Fan[k - fanN + 1] * pref;
                else ang = Fan[(k + 1) / 2] * ((k & 1) == 1 ? pref : -pref);
                Vector3 dir = Quaternion.Euler(0f, ang, 0f) * head;
                Vector3 probe = pos + dir * look, near = pos + dir * step;
                if (!hullOff && (hull(probe) || hull(near))) continue;
                if (InFootprints(footprints, probe, pos, goal) || InFootprints(footprints, near, pos, goal)) continue;
                if (!flatFound) { flatBest = dir; flatFound = true; }
                if (slopeOn)
                {
                    // Steep along the way, or the ground at the probe is steep side-on (no contouring across a steep face).
                    bool bad = SteepAlong(ground, pos, dir, look, h0, false)
                               || OnSteepGround(ground, pos + dir * (look * 0.5f)) || OnSteepGround(ground, probe);
                    if (bad)
                    {
                        if (steepState < 0) steepState = OnSteepGround(ground, pos) ? 1 : 0;
                        if (steepState == 1) bad = SteepAlong(ground, pos, dir, look, h0, true); // already on it: step down off it
                    }
                    if (bad) continue;
                }
                best = dir;
                found = true;
                side = ang == 0f ? 0 : (ang > 0f ? 1 : -1);
            }
            if (!found && !flatFound)
            {
                // PK 56: boxed in. Try the rear headings before anything else; never walk straight through a wall.
                int prefR = side == 0 ? 1 : side;
                for (int k = 0; k < RearFan.Length * 2 && !found; k++)
                {
                    float ang = RearFan[k / 2] * ((k & 1) == 0 ? prefR : -prefR);
                    Vector3 dir = Quaternion.Euler(0f, ang, 0f) * head;
                    Vector3 probe = pos + dir * look, near = pos + dir * step;
                    if (!hullOff && (hull(probe) || hull(near))) continue;
                    if (InFootprints(footprints, probe, pos, goal) || InFootprints(footprints, near, pos, goal)) continue;
                    best = dir;
                    found = true;
                }
            }
            if (!found)
            {
                if (flatFound) best = flatBest; // all steep: least-bad building-clear heading
                else if (TryExitDirection(footprints, pos, goal, out Vector3 exitDir)) best = exitDir;
                else best = EscapeDirection(footprints, hull, hullOff, pos, want, goal, look);
            }
            Vector3 n = pos + best * step;
            float u = step / dist;
            n.y = Mathf.Lerp(pos.y, goal.y, u);
            return n;
        }
    }

}
