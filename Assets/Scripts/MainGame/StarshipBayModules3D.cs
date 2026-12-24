using System.Collections.Generic;
using GameDevTV.RTS.UI;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK 42D v4 (Brian t550u / t555u: "I want the 3D map to match the conceptual map"): where every compartment of the
    /// old flat "Enter Ship" map (<see cref="StarshipInteriorLayout"/>, 15 bays) sits inside the 3D Starship. Level 1 is
    /// the upper deck, 0 the lower deck, -1 the under-deck hold beneath the lower deck floor. x in ship metres
    /// (same frame as <see cref="StarshipInteriorDeck"/>). The bays keep their indices, so the colony's build, cost and save
    /// logic is untouched; this only says where each one is drawn and clicked.
    /// </summary>
    public static class StarshipBayMap3D
    {
        public const int HoldLevel = -1;
        public const float HoldFloorY = GameDevTV.RTS.Units.StarshipCommandPostMesh.AxisY - 3.85f;   // same place inside the hull (0.9 m when it sat on airbags)
        public const float HoldHeight = StarshipInteriorDeck.LowerY - 0.3f - HoldFloorY;   // 2.48 m: up to just under the lower deck slab

        public readonly struct Zone
        {
            public readonly int Bay;
            public readonly int Level;
            public readonly float X0, X1;
            public readonly string Where;
            public Zone(int bay, int level, float x0, float x1, string where) { Bay = bay; Level = level; X0 = x0; X1 = x1; Where = where; }
            public float CenterX => (X0 + X1) * 0.5f;
        }

        static Zone Z(int bay, int level, float x0, float x1, string where) => new Zone(bay, level, x0, x1, where);

        /// <summary>One zone per 2D bay index (0..14), in bay-index order.</summary>
        public static readonly Zone[] Zones =
        {
            Z(0, 1, 5f, StarshipInteriorDeck.UpperEndX, "Upper deck · nosecone flight deck"),            // U-1 Bridge
            Z(1, 1, -4.0f, 5f, "Upper deck · lounge"),                            // U-2 Lounge (sofa + TV)
            Z(2, HoldLevel, 1.5f, 5.25f, "Under-deck hold · bunk room"),         // U-3 Crew Quarters 3 (t565u: moved down from the upper deck)
            Z(3, HoldLevel, 5.25f, 9f, "Under-deck hold · bunk room"),           // U-4 Crew Quarters 4 (t565u: moved down from the upper deck)
            Z(4, HoldLevel, -9.75f, -6f, "Under-deck hold"),                    // U-5 cargo
            Z(5, 1, -21f, -16.25f, "Upper deck · crew deck (aft)"),            // M-1 Crew Deck
            Z(6, 1, -16.25f, -11.5f, "Upper deck · crew deck (forward)"),      // M-2 Crew Deck
            Z(7, 0, -15f, -10f, "Lower deck · rest / med bay"),                // M-3 Rest Bay
            Z(8, HoldLevel, -6f, -2.25f, "Under-deck hold · bunk room"),        // M-4 Crew Quarters 1
            Z(9, HoldLevel, -2.25f, 1.5f, "Under-deck hold · bunk room"),       // M-5 Crew Quarters 2
            Z(10, 0, -21f, -18f, "Lower deck · hydroponics (aft)"),            // L-1 Hydro 1
            Z(11, 0, -18f, -15f, "Lower deck · hydroponics (forward)"),        // L-2 Hydro 2
            Z(12, HoldLevel, -21f, -17.25f, "Under-deck hold"),                 // L-3 cargo
            Z(13, HoldLevel, -17.25f, -13.5f, "Under-deck hold"),               // L-4 cargo
            Z(14, HoldLevel, -13.5f, -9.75f, "Under-deck hold"),                // L-5 cargo
        };

        /// <summary>t565u: all four buildable Crew Quarters (bays 8, 9, 2, 3) sit in the under-deck hold; the upper deck stays open.</summary>
        public static bool IsHoldBay(int bay) => TryGet(bay, out var z) && z.Level == HoldLevel;

        public static bool TryGet(int bay, out Zone z)
        {
            z = default;
            if (bay < 0 || bay >= Zones.Length) return false;
            z = Zones[bay];
            return true;
        }

        public static float FloorY(int level) => level == HoldLevel ? HoldFloorY : StarshipInteriorDeck.DeckY(level);
        public static float Height(int level) => level == HoldLevel ? HoldHeight : level == 0 ? StarshipInteriorDeck.DeckGap - 0.25f : 2.4f;

        /// <summary>Half width of the zone's far-side floor space (ship metres) at x.</summary>
        public static float HalfWidth(int level, float x)
        {
            float y = FloorY(level);
            float w = Mathf.Min(StarshipInteriorDeck.WidthAt(x, y + 0.15f), StarshipInteriorDeck.WidthAt(x, y + Height(level) - 0.1f));
            return Mathf.Max(0.3f, w);
        }

        public static Vector3 Center(int bay, float far)
        {
            if (!TryGet(bay, out var z)) return Vector3.zero;
            return new Vector3(z.CenterX, FloorY(z.Level) + Height(z.Level) * 0.5f, 0.5f * far);
        }

        /// <summary>Ray (ship metres) against the zone boxes; picks the nearest. Upper-deck zones skipped when the deck is lifted away.</summary>
        public static int Pick(Vector3 origin, Vector3 dir, bool upperShown)
        {
            int best = -1; float bestT = float.MaxValue;
            foreach (var z in Zones)
            {
                if (z.Level == 1 && !upperShown) continue;
                float y0 = FloorY(z.Level), hw = HalfWidth(z.Level, z.CenterX) + 0.3f;
                var b = new Bounds();
                b.SetMinMax(new Vector3(z.X0, y0, -hw), new Vector3(z.X1, y0 + Height(z.Level), hw));
                if (b.IntersectRay(new Ray(origin, dir), out float t) && t < bestT) { bestT = t; best = z.Bay; }
            }
            return best;
        }
    }

    /// <summary>What a bay's 3D module currently shows (drives the generated props).</summary>
    public enum StarshipModuleStage { None, Crates, HydroKit, HydroFitting, HydroRack, QuartersKit, QuartersFitting, Quarters }

    /// <summary>
    /// PK 42D v4: the buildable modules drawn inside their 3D bays from the live colony state (crates, a rack kit, black
    /// scaffolding while fitting, finished racks with one more tier per Mk level, fitted bunk stacks) plus the selection
    /// frame. Rebuilt whenever the colony's ship-module signature or the cutaway side changes. Visual only.
    /// </summary>
    public static class StarshipBayModules3D
    {
        public const string RootName = "BayModules3D";

        public static StarshipModuleStage StageOf(MainGameColony colony, int bay, out int level)
        {
            level = 0;
            var b = StarshipInteriorLayout.Effective(bay, colony);
            int rack = MainGameColony.HydroRackForBay(bay);
            int q = MainGameColony.CrewQuartersForBay(bay);
            switch (b.Kind)
            {
                case StarshipBayKind.PackedCargo: return StarshipModuleStage.Crates;
                case StarshipBayKind.HydroponicsKit:
                    return colony != null && rack >= 0 && colony.HydroRackStateOf(rack) == MainGameHydroRackState.Building
                        ? StarshipModuleStage.HydroFitting : StarshipModuleStage.HydroKit;
                case StarshipBayKind.HydroponicsRack:
                    level = colony != null && rack >= 0 ? colony.HydroRackLevelOf(rack) : 1;
                    return StarshipModuleStage.HydroRack;
                case StarshipBayKind.CrewQuartersKit:
                    return colony != null && q >= 0 && colony.CrewQuartersStateOf(q) == MainGameHydroRackState.Building
                        ? StarshipModuleStage.QuartersFitting : StarshipModuleStage.QuartersKit;
                case StarshipBayKind.CrewQuarters: return StarshipModuleStage.Quarters;
                default: return StarshipModuleStage.None; // locked landing rooms keep their built-in furniture
            }
        }

        public static string Signature(MainGameColony colony)
        {
            var sb = new System.Text.StringBuilder(40);
            for (int i = 0; i < StarshipInteriorLayout.BayCount; i++)
            {
                var s = StageOf(colony, i, out int lv);
                sb.Append((int)s).Append(lv).Append((int)StarshipBayActions.ActionOf(colony, i)).Append(StarshipBayActions.Affordable(colony, i) ? 'a' : 'n').Append(',');
            }
            return sb.ToString();
        }

        static readonly Dictionary<int, Material> matCache = new Dictionary<int, Material>();

        static Material Mat(Color c, float emit = 0f)
        {
            int key = ((Color32)c).GetHashCode() * 31 + Mathf.RoundToInt(emit * 10f);
            if (matCache.TryGetValue(key, out var m) && m != null) return m;
            var sh = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            m = new Material(sh) { name = "BayModule" };
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (emit > 0f) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissiveColor", c * emit); }
            matCache[key] = m;
            return m;
        }

        static readonly Color Crate = new Color(0.78f, 0.55f, 0.30f), Strap = new Color(1f, 0.42f, 0.10f), Scaffold = new Color(0.06f, 0.06f, 0.07f),
            White = new Color(0.92f, 0.92f, 0.90f), Leaf = new Color(0.22f, 0.62f, 0.20f), Grow = new Color(0.95f, 0.45f, 0.95f),
            Navy = new Color(0.08f, 0.13f, 0.30f), Sky = new Color(0.44f, 0.72f, 1f), Green = new Color(0.24f, 0.77f, 0.39f), Yellow = new Color(1f, 0.82f, 0.25f);

        static void Kill(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) Object.Destroy(go); else Object.DestroyImmediate(go);
        }

        static void Box(Transform parent, string name, Color c, Vector3 center, Vector3 size, float emit = 0f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) { if (Application.isPlaying) Object.Destroy(col); else Object.DestroyImmediate(col); }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = Mat(c, emit);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>
        /// Replace the module props under <paramref name="lowerRoot"/> (lower deck + hold) and <paramref name="upperRoot"/>
        /// (upper deck, lifts with it). Returns the per-bay container objects by bay index (null for locked rooms).
        /// </summary>
        public static GameObject[] Build(Transform lowerRoot, Transform upperRoot, MainGameColony colony, float far, int selectedBay, int hoverBay = -1, bool showBuildPads = true)
        {
            Clear(lowerRoot); Clear(upperRoot);
            var made = new GameObject[StarshipInteriorLayout.BayCount];
            var rootL = new GameObject(RootName).transform; rootL.SetParent(lowerRoot, false);
            var rootU = new GameObject(RootName).transform; rootU.SetParent(upperRoot, false);
            foreach (var z in StarshipBayMap3D.Zones)
            {
                var stage = StageOf(colony, z.Bay, out int level);
                var parent = z.Level == 1 ? rootU : rootL;
                if (z.Bay == selectedBay) Frame(parent, z, far, Yellow, "SelectedBayFrame");
                else if (z.Bay == hoverBay) Frame(parent, z, far, Color.white, "HoverBayFrame");
                if (showBuildPads && StarshipBayActions.ActionOf(colony, z.Bay) != StarshipBayAction.None)
                    Pad(parent, z, far, StarshipBayActions.Affordable(colony, z.Bay));
                if (stage == StarshipModuleStage.None) continue;
                var go = new GameObject("Bay" + z.Bay + "_" + stage + (level > 0 ? "_Mk" + level : ""));
                go.transform.SetParent(parent, false);
                made[z.Bay] = go;
                BuildStage(go.transform, z, stage, level, far);
            }
            return made;
        }

        public static void Clear(Transform root)
        {
            if (root == null) return;
            for (int i = root.childCount - 1; i >= 0; i--)
                if (root.GetChild(i).name == RootName) Kill(root.GetChild(i).gameObject);
        }

        public static readonly Color PadReady = new Color(0.10f, 0.95f, 0.55f), PadShort = new Color(1f, 0.62f, 0.18f);

        /// <summary>Glowing floor pad on a bay that can be built now: emerald when affordable, amber when short of Materials.</summary>
        static void Pad(Transform parent, StarshipBayMap3D.Zone z, float far, bool affordable)
        {
            var c = affordable ? PadReady : PadShort;
            float y = StarshipBayMap3D.FloorY(z.Level) + 0.02f, hw = StarshipBayMap3D.HalfWidth(z.Level, z.CenterX), len = z.X1 - z.X0;
            float zn = -0.6f, zf = hw - 0.25f, cz = (zn + zf) * 0.5f, dz = Mathf.Max(0.4f, zf - zn);
            var f = new GameObject(affordable ? "BuildPadReady" : "BuildPadShort").transform; f.SetParent(parent, false);
            Box(f, "PadFill", c * 0.55f, new Vector3(z.CenterX, y, cz * far), new Vector3(len - 0.5f, 0.01f, dz - 0.2f), 0.6f);
            Box(f, "PadEdge", c, new Vector3(z.CenterX, y + 0.01f, (zn + 0.05f) * far), new Vector3(len - 0.3f, 0.03f, 0.1f), 3f);
            Box(f, "PadEdge", c, new Vector3(z.CenterX, y + 0.01f, (zf - 0.05f) * far), new Vector3(len - 0.3f, 0.03f, 0.1f), 3f);
            Box(f, "PadEdge", c, new Vector3(z.X0 + 0.2f, y + 0.01f, cz * far), new Vector3(0.1f, 0.03f, dz), 3f);
            Box(f, "PadEdge", c, new Vector3(z.X1 - 0.2f, y + 0.01f, cz * far), new Vector3(0.1f, 0.03f, dz), 3f);
        }

        static void Frame(Transform parent, StarshipBayMap3D.Zone z, float far, Color Yellow, string name)
        {
            float y = StarshipBayMap3D.FloorY(z.Level) + 0.03f, hw = StarshipBayMap3D.HalfWidth(z.Level, z.CenterX), len = z.X1 - z.X0;
            float zn = -0.9f, zf = hw - 0.1f, cz = (zn + zf) * 0.5f, dz = zf - zn;
            var f = new GameObject(name).transform; f.SetParent(parent, false);
            Box(f, "Edge", Yellow, new Vector3(z.CenterX, y, zn * far), new Vector3(len - 0.1f, 0.05f, 0.08f), 2.5f);
            Box(f, "Edge", Yellow, new Vector3(z.CenterX, y, zf * far), new Vector3(len - 0.1f, 0.05f, 0.08f), 2.5f);
            Box(f, "Edge", Yellow, new Vector3(z.X0 + 0.08f, y, cz * far), new Vector3(0.08f, 0.05f, dz), 2.5f);
            Box(f, "Edge", Yellow, new Vector3(z.X1 - 0.08f, y, cz * far), new Vector3(0.08f, 0.05f, dz), 2.5f);
        }

        /// <summary>Bunk rack layout of a Crew Quarters bay (shared by the drawn racks and the colonists' berth spots).</summary>
        public static void RackLayout(StarshipBayMap3D.Zone z, out int levels, out int cols, out float pitch, out float w, out float baseY, out float step, out float top)
        {
            float y = StarshipBayMap3D.FloorY(z.Level), h = StarshipBayMap3D.Height(z.Level);
            levels = z.Level == StarshipBayMap3D.HoldLevel ? 2 : 3;
            cols = Mathf.CeilToInt(MainGameData.CrewQuartersBunksPerBay / (float)levels);
            pitch = (z.X1 - z.X0) / cols;
            w = Mathf.Min(0.9f, pitch - 0.2f);
            baseY = y + 0.32f;
            step = Mathf.Min(0.75f, (h - 0.55f) / Mathf.Max(1, levels - 1));
            top = baseY + (levels - 1) * step + 0.6f;
        }

        /// <summary>Far-relative z of a rack's aisle end: just past the centre line so the top bunks show under the deck edge.</summary>
        public static float RackFarEnd(float bx, float baseY) => Mathf.Min(0.15f, StarshipInteriorDeck.WidthAt(bx, baseY - 0.1f) + 0.15f);

        /// <summary>Berth j of a Crew Quarters bay: centre on the bay floor (z far-relative) and the mattress top above that floor.</summary>
        public static Vector3 Berth(StarshipBayMap3D.Zone z, int j, out float top)
        {
            RackLayout(z, out int levels, out _, out float pitch, out _, out float baseY, out float step, out _);
            int c = j / levels, lv = j % levels;
            float bx = z.X0 + (c + 0.5f) * pitch, y = StarshipBayMap3D.FloorY(z.Level);
            top = baseY + lv * step + 0.15f - y;
            return new Vector3(bx, y, RackFarEnd(bx, baseY) - 0.98f);
        }

        static void BuildStage(Transform t, StarshipBayMap3D.Zone z, StarshipModuleStage stage, int level, float far)
        {
            float y = StarshipBayMap3D.FloorY(z.Level), h = StarshipBayMap3D.Height(z.Level);
            float len = z.X1 - z.X0, cx = z.CenterX;
            float hw = StarshipBayMap3D.HalfWidth(z.Level, cx);
            float wallZ = hw - 0.15f;
            switch (stage)
            {
                case StarshipModuleStage.Crates:
                {
                    int n = Mathf.Max(1, Mathf.FloorToInt(len / 1.25f));
                    for (int i = 0; i < n; i++)
                    {
                        float x = z.X0 + (i + 0.5f) * len / n;
                        float s = Mathf.Min(1.0f, h - 0.2f);
                        for (int row = 0; row < 2; row++)
                        {
                            float zz = wallZ - 0.6f - row * 1.15f;
                            if (zz < -0.8f) break;
                            Box(t, "Crate", Crate, new Vector3(x, y + s * 0.5f, zz * far), new Vector3(1.0f, s, 1.0f));
                            Box(t, "Strap", Strap, new Vector3(x, y + s * 0.5f, zz * far), new Vector3(1.03f, 0.1f, 1.03f));
                        }
                    }
                    break;
                }
                case StarshipModuleStage.HydroKit:
                case StarshipModuleStage.QuartersKit:
                {
                    // Cleared bay with the kit crates waiting by the wall, a floor marking showing it can be fitted.
                    var mark = stage == StarshipModuleStage.HydroKit ? Green : Sky;
                    Box(t, "KitCrate", Crate, new Vector3(cx - 0.5f, y + 0.4f, (wallZ - 0.5f) * far), new Vector3(0.9f, 0.8f, 0.8f));
                    Box(t, "KitCrate", Crate, new Vector3(cx + 0.5f, y + 0.3f, (wallZ - 0.5f) * far), new Vector3(0.7f, 0.6f, 0.7f));
                    Box(t, "KitMark", mark, new Vector3(cx, y + 0.015f, (wallZ - 1.3f) * far), new Vector3(Mathf.Max(0.6f, len - 0.6f), 0.02f, 0.12f), 1.5f);
                    break;
                }
                case StarshipModuleStage.HydroFitting:
                case StarshipModuleStage.QuartersFitting:
                {
                    // Black open-rail scaffolding (Brian 2026-12-06) round the half-fitted module.
                    float top = h - 0.2f, x0 = z.X0 + 0.3f, x1 = z.X1 - 0.3f, za = wallZ - 1.4f, zb = wallZ - 0.1f;
                    foreach (float px in new[] { x0, x1 })
                        foreach (float pz in new[] { za, zb })
                            Box(t, "ScaffoldPost", Scaffold, new Vector3(px, y + top * 0.5f, pz * far), new Vector3(0.06f, top, 0.06f));
                    for (float ry = 0.6f; ry < top; ry += 0.7f)
                    {
                        Box(t, "ScaffoldRail", Scaffold, new Vector3((x0 + x1) * 0.5f, y + ry, za * far), new Vector3(x1 - x0, 0.05f, 0.05f));
                        Box(t, "ScaffoldRail", Scaffold, new Vector3((x0 + x1) * 0.5f, y + ry, zb * far), new Vector3(x1 - x0, 0.05f, 0.05f));
                    }
                    Box(t, "HalfFitted", stage == StarshipModuleStage.HydroFitting ? White : Navy, new Vector3(cx, y + 0.35f, (wallZ - 0.7f) * far), new Vector3(len - 1.0f, 0.1f, 0.9f));
                    break;
                }
                case StarshipModuleStage.HydroRack:
                {
                    // Mk I two tiers, Mk II three, Mk III four (one more grow tier per upgrade).
                    int tiers = Mathf.Clamp(level + 1, 2, 4);
                    float step = (h - 0.5f) / tiers;
                    for (int k = 0; k < tiers; k++)
                    {
                        float ty = y + 0.3f + k * step;
                        float zz = Mathf.Min(wallZ, StarshipInteriorDeck.WidthAt(cx, ty + 0.3f) - 0.2f) - 0.45f;
                        Box(t, "RackShelf", White, new Vector3(cx, ty, zz * far), new Vector3(len - 0.6f, 0.08f, 0.8f));
                        Box(t, "RackPlants", Leaf, new Vector3(cx, ty + 0.14f, zz * far), new Vector3(len - 0.8f, 0.2f, 0.65f), 0.4f);
                        Box(t, "GrowLight", Grow, new Vector3(cx, ty + step - 0.08f, zz * far), new Vector3(len - 0.6f, 0.03f, 0.5f), 2f);
                    }
                    foreach (float px in new[] { z.X0 + 0.32f, z.X1 - 0.32f })
                        Box(t, "RackPost", Navy, new Vector3(px, y + (h - 0.2f) * 0.5f, (wallZ - 0.45f) * far), new Vector3(0.07f, h - 0.2f, 0.07f));
                    break;
                }
                case StarshipModuleStage.Quarters:
                {
                    // Brian t639u/t640u: upright bunk racks, not flat pads. Each column is one rack standing across the
                    // middle of the hold: bunks stacked straight up, corner posts, a top frame; the guard rails and climbing
                    // ladders face the far-side aisle where the crew come down the hatch ladder. Bunk count unchanged.
                    RackLayout(z, out int levels, out int cols, out float pitch, out float w, out float baseY, out float step, out float top);
                    // Warm bunk-room light so the racks read in the dim hold under the deck.
                    var lamp = new GameObject("BunkRoomLight");
                    lamp.transform.SetParent(t, false);
                    lamp.transform.localPosition = new Vector3(cx, y + h - 0.25f, -1.3f * far);
                    var lt = lamp.AddComponent<Light>();
                    lt.type = LightType.Point; lt.range = 4.5f; lt.intensity = 2.2f; lt.color = new Color(1f, 0.88f, 0.7f); lt.shadows = LightShadows.None;
                    Box(t, "BunkRoomLightBar", White, new Vector3(cx, y + h - 0.04f, -0.9f * far), new Vector3(len - 0.8f, 0.04f, 0.12f), 2.5f);
                    for (int c = 0; c < cols; c++)
                    {
                        float bx = z.X0 + (c + 0.5f) * pitch;
                        float farEnd = RackFarEnd(bx, baseY);
                        float zz = farEnd - 0.98f, zNear = zz - 0.98f;
                        foreach (float px in new[] { bx - w * 0.5f - 0.05f, bx + w * 0.5f + 0.05f })
                            foreach (float pz in new[] { zNear, farEnd })
                                Box(t, "RackPost", Navy, new Vector3(px, (y + top) * 0.5f, pz * far), new Vector3(0.06f, top - y, 0.06f));
                        Box(t, "RackTop", Navy, new Vector3(bx, top, zz * far), new Vector3(w + 0.16f, 0.05f, 1.98f));
                        for (int lv = 0; lv < levels; lv++)
                        {
                            if (c * levels + lv >= MainGameData.CrewQuartersBunksPerBay) break;
                            float by = baseY + lv * step;
                            Box(t, "Bunk", White, new Vector3(bx, by, zz * far), new Vector3(w, 0.12f, 1.95f));
                            Box(t, "Mattress", Sky, new Vector3(bx, by + 0.1f, zz * far), new Vector3(w - 0.06f, 0.1f, 1.85f));
                            Box(t, "Pillow", White, new Vector3(bx, by + 0.18f, (zz - 0.75f) * far), new Vector3(w - 0.25f, 0.08f, 0.3f));
                            if (lv > 0)
                            {
                                Box(t, "GuardRail", Navy, new Vector3(bx + 0.12f, by + 0.24f, (farEnd - 0.02f) * far), new Vector3(w - 0.3f, 0.04f, 0.04f));
                                float lx = bx - w * 0.5f + 0.16f;
                                foreach (float rx in new[] { lx - 0.13f, lx + 0.13f })
                                    Box(t, "LadderRail", Scaffold, new Vector3(rx, (y + by) * 0.5f + 0.1f, (farEnd + 0.05f) * far), new Vector3(0.04f, by - y + 0.2f, 0.04f));
                                for (float ry = y + 0.25f; ry < by; ry += 0.28f)
                                    Box(t, "LadderRung", Scaffold, new Vector3(lx, ry, (farEnd + 0.05f) * far), new Vector3(0.3f, 0.035f, 0.035f));
                            }
                        }
                    }
                    break;
                }
            }
        }
    }
}
