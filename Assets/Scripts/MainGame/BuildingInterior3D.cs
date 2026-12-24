using System.Collections.Generic;
using GameDevTV.RTS.Units;
using GameDevTV.RTS.Utilities;
using UnityEngine;
using UnityEngine.Rendering;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>HGW-168: how a colonist uses one interior spot (bed, seat, or a place to stand).</summary>
    public readonly struct InteriorSpot
    {
        public readonly SeatPose Pose;      // None = stand
        public readonly string Furniture;
        public readonly Vector3 Pos;        // interior metres: floor point under the mattress centre / hips / feet
        public readonly float Top;          // lie / sit: mattress or cushion height above the floor
        public readonly Vector3 Facing;     // lie: the way the head points; sit / stand: the way the chest faces
        public readonly float HeadOffset;
        public readonly float ArmPitch, ForePitch;

        public InteriorSpot(SeatPose pose, string furniture, Vector3 pos, float top, Vector3 facing, float headOffset = 0f, float armPitch = 0f, float forePitch = 0f)
        {
            Pose = pose; Furniture = furniture; Pos = pos; Top = top; Facing = facing; HeadOffset = headOffset; ArmPitch = armPitch; ForePitch = forePitch;
        }

        public bool IsSeat => Pose != SeatPose.None;

        /// <summary>The same seat in the Starship furniture format, so the dots' existing sit / lie poses drive it unchanged.</summary>
        public StarshipSeat ToSeat(int index) =>
            new StarshipSeat(Pose == SeatPose.Lie ? StarshipRoom.Bunks : StarshipRoom.Galley, index, Pose, Furniture, Pos, Top, Facing, HeadOffset, ArmPitch, ForePitch);
    }

    /// <summary>
    /// HGW-168: one crewed building's cutaway interior. Geometry is in interior metres (1 m = <see cref="StarshipCommandPostMesh.WorldPerMeter"/>
    /// world units, the same scale the colonists are drawn at), origin at the building's base centre on the ground, +z pointing
    /// away from the camera (the far, intact side) and -z toward it (the cut-open side). Visual only: no beds, jobs or rules.
    /// New buildings (Commons, Solar Greenhouse, Science Lab) add one layout class and one line in <see cref="BuildingInteriorLayouts"/>.
    /// </summary>
    /// <summary>Who shows inside an open cutaway: the crew housed on its tile, or crew on their Commons day off.</summary>
    public enum InteriorCrew { Residents, CommonsDayOff }

    public interface IBuildingInteriorLayout
    {
        /// <summary>Building name as on its BuildingSO ("Habitat").</summary>
        string BuildingName { get; }
        /// <summary>Short name for the menu ("Enter Habitat") and the bar ("INSIDE THE HABITAT").</summary>
        string DisplayName { get; }
        /// <summary>Menu label ("Enter Habitat", "Enter Commons").</summary>
        string MenuName { get; }
        /// <summary>Who is drawn inside while the view is open (visual only).</summary>
        InteriorCrew Crew { get; }
        /// <summary>One line for the interior bar.</summary>
        string Hint { get; }
        /// <summary>Interior floor height (metres above the ground).</summary>
        float FloorY { get; }
        /// <summary>Outer radius of the building in metres (camera framing).</summary>
        float ViewRadius { get; }
        /// <summary>Shell, floor and furniture (sub-mesh = <see cref="InteriorMats"/> slot).</summary>
        void Build(InteriorMeshBuilder b);
        /// <summary>Warm interior lights (children of <paramref name="root"/>, local metres).</summary>
        void AddLights(Transform root);
        int SpotCount { get; }
        InteriorSpot Spot(int index);
        /// <summary>Spot order for a colonist who wants a bed (true) or to be up and about (false); a paused clock skips seats that need a sit pose.</summary>
        IEnumerable<int> SpotOrder(bool wantsBed, bool clockRunning);
        /// <summary>HGW-186: clamp a local interior point (metres) onto this room's walkable floor inside its walls.</summary>
        Vector3 ClampWalk(Vector3 localPos);
    }

    /// <summary>
    /// HGW-183 (Brian t807u/t810u): a layout that can close its cut side, so first-person ride-along stands inside a whole room
    /// (roof and near wall on) instead of a cutaway.
    /// </summary>
    public interface IEnclosedInteriorLayout
    {
        /// <summary>The near wall and roof the cutaway leaves out (same sub-mesh slots as Build).</summary>
        void BuildClosure(InteriorMeshBuilder b);
    }

    public static class BuildingInteriorLayouts
    {
        public static readonly HabitatInteriorLayout Habitat = new HabitatInteriorLayout();
        public static readonly CommonsInteriorLayout Commons = new CommonsInteriorLayout();
        public static readonly CommandCenterInteriorLayout CommandCenter = new CommandCenterInteriorLayout();
        public static readonly GreenhouseInteriorLayout Greenhouse = new GreenhouseInteriorLayout();
        public static readonly ScienceLabInteriorLayout ScienceLab = new ScienceLabInteriorLayout();
        public static readonly AquiferInteriorLayout Aquifer = new AquiferInteriorLayout();
        public static readonly AtmosphereProcessorInteriorLayout AtmosphereProcessor = new AtmosphereProcessorInteriorLayout();
        public static readonly WasteRecyclerInteriorLayout WasteRecycler = new WasteRecyclerInteriorLayout();
        public static readonly Co2CollectorInteriorLayout Co2Collector = new Co2CollectorInteriorLayout();
        public static readonly RegolithProcessorInteriorLayout RegolithProcessor = new RegolithProcessorInteriorLayout();
        public static readonly SabatierPlantInteriorLayout SabatierPlant = new SabatierPlantInteriorLayout();
        public static readonly GhgFactoryInteriorLayout GhgFactory = new GhgFactoryInteriorLayout();
        public static readonly ReactorInteriorLayout SmallReactor = new ReactorInteriorLayout("Small Nuclear Reactor", "Small Nuclear Reactor", heavyTier: false);
        public static readonly ReactorInteriorLayout ColonyReactor = new ReactorInteriorLayout("Colony Reactor", "Colony Reactor", heavyTier: true);

        static readonly IBuildingInteriorLayout[] All =
        {
            Habitat, Commons, CommandCenter, Greenhouse, ScienceLab, Aquifer,
            AtmosphereProcessor, WasteRecycler, Co2Collector, RegolithProcessor,
            SabatierPlant, GhgFactory, SmallReactor, ColonyReactor
        };

        /// <summary>Outdoor-only hardware (no enclosed room): solar arrays, windmills, cables, Kilopower, open pads.</summary>
        public static bool IsOutdoorOnly(MainGameBuildingId id) =>
            id == MainGameBuildingId.Solar
            || id == MainGameBuildingId.WindTurbine
            || id == MainGameBuildingId.PowerCable
            || id == MainGameBuildingId.Kilopower;

        /// <summary>Outdoor-only hardware by building name (no enclosed interior room).</summary>
        public static bool IsOutdoorOnly(string buildingName)
        {
            if (string.IsNullOrEmpty(buildingName)) return false;
            bool Has(string sub) => buildingName.IndexOf(sub, System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (Has("Solar Greenhouse")) return false;
            return Has("Solar Panel") || Has("Solar Array")
                || Has("Windmill") || Has("Wind Turbine")
                || Has("Power Cable")
                || Has("Kilopower")
                || Has("Landing Pad");
        }

        public static IBuildingInteriorLayout For(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Habitat => Habitat,
            MainGameBuildingId.Commons => Commons,
            MainGameBuildingId.Greenhouse => Greenhouse,
            MainGameBuildingId.ScienceLab => ScienceLab,
            MainGameBuildingId.Aquifer => Aquifer,
            MainGameBuildingId.Oxygen => AtmosphereProcessor,
            MainGameBuildingId.WasteRecycler => WasteRecycler,
            MainGameBuildingId.Co2Collector => Co2Collector,
            MainGameBuildingId.RegolithProcessor => RegolithProcessor,
            MainGameBuildingId.SabatierPlant => SabatierPlant,
            MainGameBuildingId.GhgFactory => GhgFactory,
            MainGameBuildingId.SmallReactor => SmallReactor,
            MainGameBuildingId.ColonyReactor => ColonyReactor,
            _ => null
        };

        public static IBuildingInteriorLayout For(string buildingName)
        {
            if (string.IsNullOrEmpty(buildingName) || IsOutdoorOnly(buildingName)) return null;
            foreach (var l in All)
                if (string.Equals(l.BuildingName, buildingName, System.StringComparison.OrdinalIgnoreCase)
                    || string.Equals(l.DisplayName, buildingName, System.StringComparison.OrdinalIgnoreCase))
                    return l;

            bool Has(string sub) => buildingName.IndexOf(sub, System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (Has("Command Center") || Has("Spaceport")) return CommandCenter;
            if (Has("GHG") || Has("Greenhouse-Gas") || Has("Greenhouse Gas")) return GhgFactory;
            if (Has("Greenhouse") || Has("Bio-Dome") || Has("BioDome") || Has("Greenery") || Has("Lichen") || Has("Biosphere")) return Greenhouse;
            if (Has("Commons")) return Commons;
            if (Has("Habitat") || Has("Apartment") || Has("Lava Tube") || Has("Barracks")) return Habitat;
            if (Has("Science Lab") || Has("Infantry School")) return ScienceLab;
            if (Has("Aquifer") || Has("Subglacial Water")) return Aquifer;
            if (Has("Atmosphere Processor") || Has("Oxygen Processor") || Has("Atmospheric Condenser")) return AtmosphereProcessor;
            if (Has("Waste Recycler") || Has("Septic")) return WasteRecycler;
            if (Has("CO2 Collector")) return Co2Collector;
            if (Has("Regolith") || Has("Iron Ore") || Has("Strip-Mine") || Has("Mining Laser") || Has("Supply Hut")) return RegolithProcessor;
            if (Has("Sabatier") || Has("Gas Well")) return SabatierPlant;
            if (Has("Colony Reactor") || Has("Magnetic Shield")) return ColonyReactor;
            if (Has("Nuclear Reactor") || Has("Geothermal")) return SmallReactor;
            return null;
        }
    }

    /// <summary>HGW-168: shared interior palette (navy / slate trim, warm light, no rainbow).</summary>
    public static class InteriorMats
    {
        public const int Shell = 0, Panel = 1, Floor = 2, Navy = 3, Steel = 4, White = 5, Bedding = 6, Cushion = 7, Strip = 8,
            Screen = 9, Glass = 10, Hazard = 11, Regolith = 12, Rib = 13, Green = 14, Plant = 15,
            Leaf = 16, Leaf2 = 17, Bark = 18, Soil = 19, Grow = 20, Tile = 21, Amber = 22,
            DarkSteel = 23, Copper = 24, CyanGlow = 25, RedLamp = 26, Count = 27;
        static Material[] mats;

        public static Material[] Get()
        {
            if (mats != null && mats[0] != null) return mats;
            mats = new Material[Count];
            mats[Shell] = Make("HabShell", new Color(0.86f, 0.84f, 0.79f), Color.black, 0.02f, 0.3f);
            mats[Panel] = Make("HabPanel", new Color(0.80f, 0.82f, 0.85f), Color.black, 0.05f, 0.4f);
            mats[Floor] = Make("HabFloor", new Color(0.24f, 0.27f, 0.31f), Color.black, 0.2f, 0.35f);
            mats[Navy] = Make("HabNavy", new Color(0.08f, 0.13f, 0.30f), Color.black, 0.2f, 0.45f);
            mats[Steel] = Make("HabSteel", new Color(0.66f, 0.69f, 0.73f), Color.black, 0.55f, 0.45f);
            mats[White] = Make("HabWhite", new Color(0.93f, 0.93f, 0.91f), Color.black, 0.05f, 0.5f);
            mats[Bedding] = Make("HabBedding", new Color(0.16f, 0.24f, 0.48f), Color.black, 0f, 0.2f);
            mats[Cushion] = Make("HabCushion", new Color(0.95f, 0.48f, 0.14f), Color.black, 0f, 0.25f);
            mats[Strip] = Make("HabStrip", new Color(1f, 0.86f, 0.62f), new Color(1f, 0.78f, 0.48f) * 2.2f, 0f, 0.5f);
            mats[Screen] = Make("HabScreen", new Color(0.10f, 0.25f, 0.45f), new Color(0.30f, 0.65f, 1f) * 1.4f, 0f, 0.9f);
            mats[Glass] = Make("HabGlass", new Color(0.55f, 0.75f, 0.95f), new Color(0.55f, 0.72f, 0.95f) * 0.9f, 0.1f, 0.95f);
            mats[Hazard] = Make("HabHazard", new Color(0.98f, 0.78f, 0.10f), Color.black, 0f, 0.3f);
            mats[Regolith] = Make("HabRegolithBags", new Color(0.50f, 0.30f, 0.19f), Color.black, 0f, 0.12f);
            mats[Rib] = Make("HabRib", new Color(0.46f, 0.49f, 0.54f), Color.black, 0.6f, 0.5f);
            mats[Green] = Make("HabGreenLamp", new Color(0.2f, 0.9f, 0.45f), new Color(0.15f, 0.95f, 0.4f) * 1.6f, 0f, 0.5f);
            mats[Plant] = Make("HabPlant", new Color(0.22f, 0.62f, 0.20f), new Color(0.15f, 0.45f, 0.10f) * 0.4f, 0f, 0.3f);
            mats[Leaf] = Make("Leaf", new Color(0.20f, 0.52f, 0.20f), new Color(0.08f, 0.22f, 0.06f) * 0.5f, 0f, 0.25f);
            mats[Leaf2] = Make("Leaf2", new Color(0.38f, 0.68f, 0.24f), new Color(0.14f, 0.30f, 0.06f) * 0.5f, 0f, 0.25f);
            mats[Bark] = Make("Bark", new Color(0.36f, 0.24f, 0.15f), Color.black, 0f, 0.2f);
            mats[Soil] = Make("Soil", new Color(0.25f, 0.17f, 0.12f), Color.black, 0f, 0.1f);
            mats[Grow] = Make("GrowLamp", new Color(1f, 0.66f, 0.48f), new Color(1f, 0.55f, 0.36f) * 2.2f, 0f, 0.5f);
            mats[Tile] = Make("Tile", new Color(0.70f, 0.71f, 0.70f), Color.black, 0.05f, 0.45f);
            mats[Amber] = Make("Amber", new Color(0.96f, 0.64f, 0.16f), Color.black, 0f, 0.3f);
            mats[DarkSteel] = Make("DarkSteel", new Color(0.22f, 0.25f, 0.29f), Color.black, 0.72f, 0.35f);
            mats[Copper] = Make("Copper", new Color(0.76f, 0.44f, 0.24f), Color.black, 0.80f, 0.55f);
            mats[CyanGlow] = Make("CyanGlow", new Color(0.18f, 0.82f, 1.0f), new Color(0.18f, 0.85f, 1.0f) * 1.8f, 0f, 0.85f);
            mats[RedLamp] = Make("RedLamp", new Color(0.95f, 0.20f, 0.18f), new Color(0.95f, 0.18f, 0.15f) * 1.6f, 0f, 0.5f);
            return mats;
        }

        static Material Make(string name, Color c, Color emission, float metal, float smooth)
        {
            var m = TTShader.CreateLit("Interior_" + name);
            if (m == null) return null;
            m.name = "Interior_" + name;
            m.enableInstancing = true;
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (emission.maxColorComponent > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissiveColor", emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            return m;
        }
    }

    /// <summary>HGW-168: tiny procedural mesh builder for interiors (metres, one sub-mesh per <see cref="InteriorMats"/> slot).</summary>
    public sealed class InteriorMeshBuilder
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<int>[] T;

        public InteriorMeshBuilder(int subs) { T = new List<int>[subs]; for (int i = 0; i < subs; i++) T[i] = new List<int>(); }

        public void Tri(int m, Vector3 a, Vector3 b, Vector3 c, Vector3 n)
        {
            int i = V.Count;
            V.Add(a); V.Add(b); V.Add(c);
            N.Add(n); N.Add(n); N.Add(n);
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) >= 0f) { T[m].Add(i); T[m].Add(i + 1); T[m].Add(i + 2); }
            else { T[m].Add(i); T[m].Add(i + 2); T[m].Add(i + 1); }
        }

        public void Quad(int m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n) => Quad(m, a, b, c, d, n, n, n, n, n);

        /// <summary>Quad with per-corner normals (smooth curved walls); <paramref name="face"/> decides the winding.</summary>
        public void Quad(int m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, Vector3 face)
        {
            int i = V.Count;
            V.Add(a); V.Add(b); V.Add(c); V.Add(d);
            N.Add(na); N.Add(nb); N.Add(nc); N.Add(nd);
            bool front = Vector3.Dot(Vector3.Cross(b - a, c - a), face) > 0f;
            if (front) { T[m].Add(i); T[m].Add(i + 1); T[m].Add(i + 2); T[m].Add(i); T[m].Add(i + 2); T[m].Add(i + 3); }
            else { T[m].Add(i); T[m].Add(i + 2); T[m].Add(i + 1); T[m].Add(i); T[m].Add(i + 3); T[m].Add(i + 2); }
        }

        /// <summary>Box by centre and size (x, y, z), turned <paramref name="yawDeg"/> about +y (Unity yaw).</summary>
        public void Box(int m, Vector3 c, Vector3 size, float yawDeg = 0f)
        {
            Quaternion q = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 h = size * 0.5f;
            Vector3 ax = q * Vector3.right, ay = Vector3.up, az = q * Vector3.forward;
            Face(m, c, ax, h.x, ay * h.y, az * h.z);
            Face(m, c, -ax, h.x, ay * h.y, az * h.z);
            Face(m, c, ay, h.y, ax * h.x, az * h.z);
            Face(m, c, -ay, h.y, ax * h.x, az * h.z);
            Face(m, c, az, h.z, ax * h.x, ay * h.y);
            Face(m, c, -az, h.z, ax * h.x, ay * h.y);
        }

        void Face(int m, Vector3 c, Vector3 n, float d, Vector3 u, Vector3 v)
        {
            Vector3 o = c + n * d;
            Quad(m, o - u - v, o - u + v, o + u + v, o + u - v, n);
        }

        public static Vector3 Radial(float deg) { float a = deg * Mathf.Deg2Rad; return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); }
        public static Vector3 Tangent(float deg) { float a = deg * Mathf.Deg2Rad; return new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)); }

        /// <summary>Point at polar angle <paramref name="deg"/> (from +x toward +z), radius <paramref name="r"/>, tangential offset <paramref name="s"/>.</summary>
        public static Vector3 Polar(float deg, float r, float s, float y) => Radial(deg) * r + Tangent(deg) * s + Vector3.up * y;

        /// <summary>Box laid along the radius at angle <paramref name="deg"/>: size = (radial, height, tangential).</summary>
        public void BoxRadial(int m, float deg, float r, float s, float y, float radial, float height, float tangential) =>
            Box(m, Polar(deg, r, s, y), new Vector3(radial, height, tangential), -deg);

        /// <summary>Flat disc (n facing up or down).</summary>
        public void Disc(int m, Vector3 c, float r, int segs, bool up)
        {
            Vector3 n = up ? Vector3.up : Vector3.down;
            for (int i = 0; i < segs; i++)
            {
                float a0 = i * 360f / segs, a1 = (i + 1) * 360f / segs;
                Tri(m, c, c + Radial(a0) * r, c + Radial(a1) * r, n);
            }
        }

        /// <summary>Flat ring on a horizontal plane.</summary>
        public void Annulus(int m, Vector3 c, float r0, float r1, float a0, float a1, int segs, bool up)
        {
            Vector3 n = up ? Vector3.up : Vector3.down;
            for (int i = 0; i < segs; i++)
            {
                float t0 = Mathf.Lerp(a0, a1, i / (float)segs), t1 = Mathf.Lerp(a0, a1, (i + 1) / (float)segs);
                Quad(m, c + Radial(t0) * r0, c + Radial(t0) * r1, c + Radial(t1) * r1, c + Radial(t1) * r0, n);
            }
        }

        /// <summary>Cylinder side between <paramref name="y0"/> and <paramref name="y1"/>; outward true faces out, else in.</summary>
        public void Cyl(int m, Vector3 c, float r, float y0, float y1, float a0, float a1, int segs, bool outward)
        {
            float sg = outward ? 1f : -1f;
            for (int i = 0; i < segs; i++)
            {
                float t0 = Mathf.Lerp(a0, a1, i / (float)segs), t1 = Mathf.Lerp(a0, a1, (i + 1) / (float)segs);
                Vector3 n0 = Radial(t0) * sg, n1 = Radial(t1) * sg, nf = Radial((t0 + t1) * 0.5f) * sg;
                Vector3 p0 = c + Radial(t0) * r, p1 = c + Radial(t1) * r;
                Quad(m, p0 + Vector3.up * y0, p1 + Vector3.up * y0, p1 + Vector3.up * y1, p0 + Vector3.up * y1, n0, n1, n1, n0, nf);
            }
        }

        /// <summary>Low-poly blob (ellipsoid with a little wobble) for foliage; flat faces.</summary>
        public void Blob(int m, Vector3 c, Vector3 r, int segs = 9, int rings = 6)
        {
            float seed = c.x * 7.1f + c.z * 3.7f + c.y * 1.3f;
            Vector3 P(float la, float lo)
            {
                float a = la * Mathf.Deg2Rad, o = lo * Mathf.Deg2Rad;
                float k = 1f + 0.13f * Mathf.Cos(a) * Mathf.Sin(3f * o + seed) * Mathf.Cos(2f * a + seed);
                return c + new Vector3(Mathf.Cos(a) * Mathf.Cos(o) * r.x, Mathf.Sin(a) * r.y, Mathf.Cos(a) * Mathf.Sin(o) * r.z) * k;
            }
            for (int j = 0; j < rings; j++)
            {
                float la0 = -90f + 180f * j / rings, la1 = -90f + 180f * (j + 1) / rings;
                for (int i = 0; i < segs; i++)
                {
                    float lo0 = 360f * i / segs, lo1 = 360f * (i + 1) / segs;
                    Vector3 p00 = P(la0, lo0), p01 = P(la0, lo1), p10 = P(la1, lo0), p11 = P(la1, lo1);
                    if (j > 0) Out(m, c, p00, p01, p11);
                    if (j < rings - 1) Out(m, c, p00, p11, p10);
                }
            }
        }

        void Out(int m, Vector3 c, Vector3 a, Vector3 b, Vector3 d)
        {
            Vector3 n = Vector3.Cross(b - a, d - a).normalized;
            if (Vector3.Dot(n, (a + b + d) / 3f - c) < 0f) n = -n;
            Tri(m, a, b, d, n);
        }

        /// <summary>Square beam of width <paramref name="w"/> from <paramref name="p0"/> to <paramref name="p1"/> (any direction).</summary>
        public void Beam(int m, Vector3 p0, Vector3 p1, float w)
        {
            Vector3 d = (p1 - p0).normalized;
            Vector3 s = Vector3.Cross(d, Vector3.up);
            s = s.sqrMagnitude < 1e-6f ? Vector3.right : s.normalized;
            Vector3 u = Vector3.Cross(s, d).normalized;
            Vector3 hs = s * (w * 0.5f), hu = u * (w * 0.5f);
            Quad(m, p0 + hs - hu, p1 + hs - hu, p1 + hs + hu, p0 + hs + hu, s);
            Quad(m, p0 - hs - hu, p1 - hs - hu, p1 - hs + hu, p0 - hs + hu, -s);
            Quad(m, p0 - hs + hu, p1 - hs + hu, p1 + hs + hu, p0 + hs + hu, u);
            Quad(m, p0 - hs - hu, p1 - hs - hu, p1 + hs - hu, p0 + hs - hu, -u);
            Quad(m, p1 - hs - hu, p1 + hs - hu, p1 + hs + hu, p1 - hs + hu, d);
            Quad(m, p0 - hs - hu, p0 + hs - hu, p0 + hs + hu, p0 - hs + hu, -d);
        }

        public Mesh ToMesh(Mesh mesh, string name)
        {
            if (mesh == null) mesh = new Mesh { name = name };
            mesh.Clear();
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(V);
            mesh.SetNormals(N);
            mesh.subMeshCount = T.Length;
            for (int i = 0; i < T.Length; i++) mesh.SetTriangles(T[i], i);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>
    /// HGW-168: the live cutaway interior of one building. While open the building's solid shell is hidden and this root
    /// (geometry, lights) is shown in its place, turned so the cut-open side faces the camera. Colonists housed there are
    /// drawn inside by <see cref="MainGameColonistDots"/> (indoor jumpsuits, at the layout's beds / seats / floor spots).
    /// Only one interior is open at a time (<see cref="Open"/>). Visual only.
    /// </summary>
    public sealed class BuildingInterior3D : MonoBehaviour
    {
        /// <summary>The open interior, or null.</summary>
        public static BuildingInterior3D Open { get; private set; }
        static int serialCounter;

        public IBuildingInteriorLayout Layout { get; private set; }
        public Transform Building { get; private set; }
        /// <summary>Colony board tile this building stands on (-1 in previews).</summary>
        public int Tile { get; private set; } = -1;
        /// <summary>Changes on every open, so colonists re-pick their spots.</summary>
        public int Serial { get; private set; }
        public bool IsShown => shown;
        public Transform Root => transform;
        /// <summary>World yaw of the far (+z) direction.</summary>
        public float Yaw { get; private set; }

        readonly List<Renderer> hidden = new List<Renderer>();
        GameObject geo;
        GameObject closure; // HGW-183: near wall + roof, on only while Enclosed
        /// <summary>HGW-183: open whole (first-person ride-along): the cut side is closed and the room stops turning to the camera.</summary>
        public bool Enclosed { get; private set; }
        bool shown;
        float nextPick;

        /// <summary>Find or build the interior for this building (child of the building, hidden until <see cref="SetOpen"/>).</summary>
        public static BuildingInterior3D Ensure(Transform building, IBuildingInteriorLayout layout, int tile)
        {
            if (building == null || layout == null) return null;
            var existing = building.GetComponentInChildren<BuildingInterior3D>(true);
            if (existing != null && existing.Layout == layout) { existing.Tile = tile; return existing; }
            // HGW-185: an empty room built for another building name on this object is rebuilt for this one.
            if (existing != null && existing.Layout is EmptyBuildingInteriorLayout && layout is EmptyBuildingInteriorLayout)
            {
                existing.gameObject.SetActive(false);
                Object.Destroy(existing.gameObject);
            }
            var go = new GameObject("BuildingInterior3D_" + layout.BuildingName);
            go.transform.SetParent(building, false);
            var me = go.AddComponent<BuildingInterior3D>();
            me.Layout = layout;
            me.Building = building;
            me.Tile = tile;
            me.Build();
            me.SetShown(false);
            return me;
        }

        /// <summary>Open (one at a time) or close this interior. Closing puts the building's shell back.</summary>
        public void SetOpen(bool on, Camera cam)
        {
            if (on)
            {
                if (Open != null && Open != this) Open.SetOpen(false, cam);
                Open = this;
                Serial = ++serialCounter;
                FaceCamera(cam, force: true);
                SetShown(true);
            }
            else
            {
                if (Open == this) Open = null;
                Enclosed = false;
                SetShown(false);
            }
        }

        /// <summary>Keep the cut side toward the camera when the player orbits well round (re-picks with hysteresis).</summary>
        public void Tick(Camera cam)
        {
            if (!shown) return;
            HideShell();
            AlignToOutpostHub();
            SyncExteriorHidden();
            if (Enclosed) return; // HGW-183: the player stands inside; turning the room would swing the furniture round them
            if (Time.unscaledTime < nextPick) return;
            nextPick = Time.unscaledTime + 0.4f;
            FaceCamera(cam, force: false);
        }

        public void FaceCamera(Camera cam, bool force)
        {
            float yaw = Yaw;
            if (cam != null)
            {
                Vector3 f = transform.position - cam.transform.position;
                f.y = 0f;
                if (f.sqrMagnitude < 1e-6f) f = cam.transform.forward;
                f.y = 0f;
                if (f.sqrMagnitude > 1e-6f) yaw = Quaternion.LookRotation(f.normalized, Vector3.up).eulerAngles.y;
            }
            if (!force && Mathf.Abs(Mathf.DeltaAngle(yaw, Yaw)) < 60f) return;
            SetYaw(yaw);
        }

        /// <summary>Turn the interior so its far side points along world yaw <paramref name="yaw"/> (previews call this directly).</summary>
        public void SetYaw(float yaw)
        {
            Yaw = yaw;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        public Vector3 ToWorld(Vector3 m) => transform.TransformPoint(m);

        /// <summary>Convert a world position into interior metres.</summary>
        public Vector3 ToLocal(Vector3 world) => transform.InverseTransformPoint(world);

        /// <summary>HGW-186: clamp a colonist dot world position onto this room's walkable floor.</summary>
        public Vector3 ClampDotWorld(Vector3 dotWorld, float lift)
        {
            if (Layout == null) return dotWorld;
            Vector3 m = Layout.ClampWalk(ToLocal(dotWorld - Vector3.up * lift));
            return ToWorld(m) + Vector3.up * lift;
        }

        /// <summary>HGW-186: clamp one player-controlled step onto this room's walkable floor.</summary>
        public Vector3 ClampStepWorld(Vector3 fromDot, Vector3 toDot, float lift) => ClampDotWorld(toDot, lift);

        void Build()
        {
            float parentScale = Building != null ? Mathf.Max(0.0001f, Building.lossyScale.x) : 1f;
            transform.localPosition = Vector3.zero;
            transform.localScale = Vector3.one * (StarshipCommandPostMesh.WorldPerMeter / parentScale);
            geo = new GameObject("Geometry");
            geo.transform.SetParent(transform, false);
            var mf = geo.AddComponent<MeshFilter>();
            var mr = geo.AddComponent<MeshRenderer>();
            mr.sharedMaterials = InteriorMats.Get();
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            var b = new InteriorMeshBuilder(InteriorMats.Count);
            Layout.Build(b);
            mf.sharedMesh = b.ToMesh(null, "Interior_" + Layout.BuildingName);
            Layout.AddLights(geo.transform);
        }

        /// <summary>HGW-183: close the cut side (first-person ride-along) or open it again (cutaway).</summary>
        public void SetEnclosed(bool on)
        {
            Enclosed = on && Layout is IEnclosedInteriorLayout;
            if (Enclosed && closure == null) BuildClosure();
            if (closure != null && closure.activeSelf != (Enclosed && shown)) closure.SetActive(Enclosed && shown);
            if (shown) AlignToOutpostHub();
            SyncExteriorHidden();
        }

        void BuildClosure()
        {
            if (!(Layout is IEnclosedInteriorLayout enc)) return;
            closure = new GameObject("Closure");
            closure.transform.SetParent(transform, false);
            var cmf = closure.AddComponent<MeshFilter>();
            var cmr = closure.AddComponent<MeshRenderer>();
            cmr.sharedMaterials = InteriorMats.Get();
            cmr.shadowCastingMode = ShadowCastingMode.On;
            cmr.receiveShadows = true;
            var b = new InteriorMeshBuilder(InteriorMats.Count);
            enc.BuildClosure(b);
            cmf.sharedMesh = b.ToMesh(null, "InteriorClosure_" + Layout.BuildingName);
            closure.SetActive(false);
        }

        void SetShown(bool on)
        {
            shown = on;
            if (geo != null && geo.activeSelf != on) geo.SetActive(on);
            if (closure != null && closure.activeSelf != (on && Enclosed)) closure.SetActive(on && Enclosed);
            if (on) { AlignToOutpostHub(); HideShell(); }
            else
            {
                InteriorExteriorHider.Release(this); // restore exterior terrain / rocks / rings hidden while indoors
                foreach (var r in hidden) if (r != null) r.enabled = true;
                hidden.Clear();
            }
        }

        /// <summary>The building's own solid body (its "Building Mesh"), swapped out while the cutaway shows.</summary>
        /// <summary>Brian 2026-12-19: hide exterior terrain, rocks, berms, pads and ground rings while this room is shown enclosed.</summary>
        void SyncExteriorHidden()
        {
            if (shown && Enclosed) InteriorExteriorHider.Tick(this);
            else InteriorExteriorHider.Release(this);
        }

        /// <summary>Align the Outpost Command Center room with the raised OutpostHubVisual (seated on the highest terrain).</summary>
        void AlignToOutpostHub()
        {
            if (!(Layout is CommandCenterInteriorLayout) || Building == null) return;
            var hub = Building.Find("OutpostHubVisual");
            if (hub == null) return;
            Vector3 lp = transform.localPosition;
            float localY = Building.InverseTransformPoint(hub.position).y;
            if (Mathf.Abs(lp.y - localY) > 0.0005f) transform.localPosition = new Vector3(lp.x, localY, lp.z);
        }

        void HideShell()
        {
            if (Building == null) return;
            bool isCmd = Layout is CommandCenterInteriorLayout;
            Transform hubVis = isCmd ? Building.Find("OutpostHubVisual") : null;
            foreach (var r in Building.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (r == null || !r.enabled || r.transform.IsChildOf(transform)) continue;
                bool match = r.gameObject.name == "Building Mesh"
                    || (hubVis != null && r.transform.IsChildOf(hubVis));
                if (!match) continue;
                r.enabled = false;
                if (!hidden.Contains(r)) hidden.Add(r);
            }
        }

        void OnDisable()
        {
            InteriorExteriorHider.Release(this);
        }

        void OnDestroy()
        {
            InteriorExteriorHider.Release(this);
            if (Open == this) Open = null;
            foreach (var r in hidden) if (r != null) r.enabled = true;
            hidden.Clear();
        }
    }
}

