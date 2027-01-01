using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.Units
{
    /// <summary>
    /// Authored building bodies for the themed prefabs that used to be a Unity primitive.
    /// Each mesh sits on y = 0 and stays inside a hex (about 4.5 m across).
    /// Submeshes: 0 hull, 1 steel, 2 pit, 3 glass, 4 trim.
    /// </summary>
    public static class ColonyBuildingMeshLibrary
    {
        public const int Hull = 0;
        public const int Steel = 1;
        public const int Pit = 2;
        public const int Glass = 3;
        public const int Trim = 4;

        /// <summary>Atmosphere Processor vent stack position (mesh XZ) and lamp top; SmokestackVisuals aims its plume here.</summary>
        public static readonly Vector2 OxygenVentXZ = new Vector2(0.05f, 0.2f);

        /// <summary>
        /// Item 50: half-size of a colony building's square foundation pad. Grid columns are 3.75 m apart, so pads stop
        /// a hair short of 1.875 m and neighbouring pads read as neat separate slabs.
        /// </summary>
        public static float FoundationHalf(float oldDiscRadius) => Mathf.Min(1.82f, oldDiscRadius);

        public static Mesh Build(string buildingName)
        {
            // Item 45: pressurized inflatables come from the Blender models first (unless BuildHardSciFi is requested).
            var inflatable = InflatableBuildingMeshes.TryBuild(buildingName);
            if (inflatable != null) return inflatable;
            return BuildHardSciFi(buildingName);
        }

        /// <summary>
        /// HGW-346: Hard-sci-fi ribbed/geodesic/industrial procedural meshes matching the FMV look,
        /// with height-mapped UVs and tangents for Martian dust weathering &amp; HDRP normal maps.
        /// </summary>
        public static Mesh BuildHardSciFi(string buildingName)
        {
            var d = new Draft();
            switch (buildingName)
            {
                case "Deep-Core Mining Laser": Laser(d); break;
                case "Basalt Strip-Mine":
                case "Regolith Processor": StripMine(d); break;
                case "Iron Ore Extractor": Iron(d); break;
                case "Gas Well":
                case "CO2 Collector": GasWell(d); break;
                case "GHG Factory": Factory(d); break;
                case "Waste Recycler": WasteRecycler(d); break; // PK item 67
                case "Moderate Heater": ModerateHeater(d); break; // M85
                case "Water Pump": WaterPump(d); break; // M86
                case "Outdoor Farm": OutdoorFarm(d); break; // HGW-340
                case "Hydroponics": Hydroponics(d); break; // HGW-423
                case "QRF Station": QrfStation(d); break; // HGW-425
                case "Foundry": Foundry(d); break; // HGW-431
                case "Carbon Dioxide Import Laser": ImportLaser(d); break;
                case "Atmospheric Condenser":
                case "Sabatier Plant": Condenser(d); break;
                case "Urban Green Commons": Commons(d); break;
                case "Subterranean Apartment Block": Apartments(d); break;
                case "Subglacial Water Extractor": Subglacial(d); break;
                case "Solar Greenhouse": Greenhouse(d); break;
                case "Solar Array":
                case "Solar Panel": SolarArray(d); break;
                case "Sector Command Center":
                case "Science Lab": SectorCommand(d); break;
                case "Methanogenic Microbe Spreader": Spreader(d); break;
                case "Magnetic Shield Generator":
                case "Small Nuclear Reactor": Shield(d); break;
                case "Kilopower Unit": Kilopower(d); break;
                case "Colony Reactor": ColonyReactor(d); break;
                case "Power Cable": PowerCable(d); break;
                case "Lichen Nursery": Nursery(d); break;
                case "Lava Tube Outpost": LavaTube(d); break;
                case "Habitat": HabitatDomes(d); break;
                case "Atmosphere Processor":
                case "Oxygen Processor": OxygenProcessor(d); break;
                case "Inflatable Bio-Dome": Dome(d, 1.55f, true); break;
                case "Greenery Dome": Dome(d, 1.25f, false); break;
                case "Windmill":
                case "Wind Turbine":
                case "Wind Mill": Windmill(d); break;
                case "Geothermal Generator": Geothermal(d); break;
                case "Genetically Modified Algae Spreader": Algae(d); break;
                case "Biosphere Center": Biosphere(d); break;
                default: return null;
            }
            return d.ToMesh(buildingName);
        }

        static void Laser(Draft d)
        {
            d.SquarePad(FoundationHalf(2.15f), 0.04f, 0.025f, Hull); // Item 50: square foundation pad (was a round disc)
            d.Slope(0.04f, 1.85f, 0.42f, 1.15f, 20, Pit);
            d.Disc(new Vector3(0f, 0.42f, 0f), 1.15f, 0f, 16, Pit);
            d.Box(new Vector3(0f, 0.5f, 1.35f), new Vector3(2.4f, 0.08f, 0.16f), Steel);
            d.Box(new Vector3(0f, 0.5f, -1.35f), new Vector3(2.4f, 0.08f, 0.16f), Steel);
            d.Box(new Vector3(-1.15f, 0.7f, 0f), new Vector3(0.12f, 1.2f, 0.12f), Steel);
            d.Box(new Vector3(1.15f, 0.7f, 0f), new Vector3(0.12f, 1.2f, 0.12f), Steel);
            d.Box(new Vector3(0f, 1.28f, 0f), new Vector3(2.5f, 0.1f, 0.16f), Steel);
            d.Box(new Vector3(0f, 1.05f, 0f), new Vector3(0.28f, 0.22f, 0.28f), Trim);
            d.Cylinder(new Vector3(0f, 0.72f, 0f), 0.035f, 0.55f, 6, Vector3.up, Trim);
        }

        static void StripMine(Draft d)
        {
            d.Box(new Vector3(0f, 0.06f, 0f), new Vector3(4.2f, 0.12f, 3.2f), Hull);
            d.Box(new Vector3(0f, 0.28f, 0f), new Vector3(2.6f, 0.36f, 1.5f), Pit);
            d.Box(new Vector3(0f, 0.55f, 1.15f), new Vector3(3.2f, 0.12f, 0.35f), Steel);
            d.Box(new Vector3(1.35f, 0.42f, 1.15f), new Vector3(0.4f, 0.4f, 0.4f), Steel);
            d.Cylinder(new Vector3(-1.15f, 0.55f, 0.15f), 0.55f, 0.18f, 12, Vector3.forward, Steel);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                d.Box(new Vector3(-1.15f + Mathf.Cos(a) * 0.48f, 0.55f + Mathf.Sin(a) * 0.48f, 0.15f),
                    new Vector3(0.16f, 0.22f, 0.22f), Trim);
            }
            d.Box(new Vector3(1.5f, 0.35f, -1.15f), new Vector3(0.9f, 0.45f, 0.7f), Hull);
        }

        static void LatticeDrillMast(Draft d, Vector3 basePos, float baseHalf, float topHalf, float height, int stages)
        {
            float stageH = height / stages;
            for (int s = 0; s < stages; s++)
            {
                float y0 = basePos.y + s * stageH;
                float y1 = y0 + stageH;
                float t0 = s / (float)stages;
                float t1 = (s + 1) / (float)stages;
                float h0 = Mathf.Lerp(baseHalf, topHalf, t0);
                float h1 = Mathf.Lerp(baseHalf, topHalf, t1);
                Vector3[] c0 = {
                    new Vector3(basePos.x - h0, y0, basePos.z - h0),
                    new Vector3(basePos.x + h0, y0, basePos.z - h0),
                    new Vector3(basePos.x + h0, y0, basePos.z + h0),
                    new Vector3(basePos.x - h0, y0, basePos.z + h0)
                };
                Vector3[] c1 = {
                    new Vector3(basePos.x - h1, y1, basePos.z - h1),
                    new Vector3(basePos.x + h1, y1, basePos.z - h1),
                    new Vector3(basePos.x + h1, y1, basePos.z + h1),
                    new Vector3(basePos.x - h1, y1, basePos.z + h1)
                };
                for (int i = 0; i < 4; i++)
                {
                    int next = (i + 1) % 4;
                    d.Beam(c0[i], c1[i], 0.055f, Steel);          // vertical corner chord
                    d.Beam(c1[i], c1[next], 0.042f, Steel);       // horizontal tier bar
                    d.Beam(c0[i], c1[next], 0.032f, Steel);       // X-brace 1
                    d.Beam(c0[next], c1[i], 0.032f, Steel);       // X-brace 2
                }
            }
            // Crown pulley block & amber work beacon
            d.Box(new Vector3(basePos.x, basePos.y + height + 0.08f, basePos.z), new Vector3(topHalf * 2.4f, 0.14f, topHalf * 2.4f), Steel);
            d.Box(new Vector3(basePos.x, basePos.y + height + 0.20f, basePos.z), new Vector3(0.16f, 0.10f, 0.16f), Trim);
            // Central rotary drill string & kelly drive
            d.Cylinder(new Vector3(basePos.x, basePos.y + height * 0.5f, basePos.z), 0.065f, height, 10, Vector3.up, Pit);
            d.Cylinder(new Vector3(basePos.x, basePos.y + 0.25f, basePos.z), 0.24f, 0.28f, 12, Vector3.up, Steel);
            // Hydraulic diagonal outrigger struts from mast mid-tier to chassis corners
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    d.Beam(
                        new Vector3(basePos.x + sx * baseHalf * 0.9f, basePos.y + height * 0.36f, basePos.z + sz * baseHalf * 0.9f),
                        new Vector3(basePos.x + sx * (baseHalf + 0.62f), basePos.y, basePos.z + sz * (baseHalf + 0.55f)),
                        0.045f, Trim);
        }

        static void Iron(Draft d)
        {
            d.SquarePad(FoundationHalf(1.80f), 0.06f, 0.025f, Pit);
            d.Box(new Vector3(0f, 0.18f, 0f), new Vector3(3.1f, 0.20f, 2.3f), Steel);
            LatticeDrillMast(d, new Vector3(-0.35f, 0.28f, 0f), 0.42f, 0.22f, 3.05f, 4);
            // Side ore hopper & twin storage tanks
            d.Box(new Vector3(1.05f, 0.65f, 0.35f), new Vector3(0.85f, 0.78f, 1.05f), Hull);
            d.Cylinder(new Vector3(1.05f, 0.62f, -0.65f), 0.30f, 0.92f, 12, Vector3.right, Hull);
            d.Box(new Vector3(1.05f, 1.10f, 0.35f), new Vector3(0.75f, 0.10f, 0.92f), Trim);
            d.Beam(new Vector3(-0.05f, 0.85f, 0.25f), new Vector3(0.72f, 0.95f, 0.35f), 0.07f, Steel);
        }

        static void GasWell(Draft d)
        {
            d.SquarePad(FoundationHalf(1.78f), 0.06f, 0.025f, Pit);
            d.Box(new Vector3(0f, 0.18f, 0f), new Vector3(3.0f, 0.18f, 2.2f), Steel);
            LatticeDrillMast(d, new Vector3(-0.45f, 0.27f, 0f), 0.38f, 0.18f, 2.95f, 4);
            // Pressurized vertical gas separator tanks + manifold pipes
            d.Cylinder(new Vector3(0.85f, 0.95f, 0.52f), 0.34f, 1.35f, 14, Vector3.up, Hull);
            d.Cylinder(new Vector3(0.85f, 0.95f, -0.45f), 0.34f, 1.35f, 14, Vector3.up, Hull);
            d.Cylinder(new Vector3(0.85f, 1.25f, 0.52f), 0.36f, 0.06f, 14, Vector3.up, Trim);
            d.Cylinder(new Vector3(0.85f, 1.25f, -0.45f), 0.36f, 0.06f, 14, Vector3.up, Trim);
            d.Beam(new Vector3(-0.15f, 0.72f, 0.15f), new Vector3(0.85f, 0.72f, 0.52f), 0.065f, Steel);
            d.Beam(new Vector3(0.85f, 1.48f, 0.52f), new Vector3(0.85f, 1.48f, -0.45f), 0.065f, Steel);
        }

        static void Factory(Draft d)
        {
            d.Box(new Vector3(0f, 0.55f, 0f), new Vector3(3.4f, 1.0f, 2.2f), Hull);
            d.Box(new Vector3(0f, 1.12f, 0f), new Vector3(3.6f, 0.16f, 2.4f), Steel);
            d.Cylinder(new Vector3(-0.9f, 1.7f, 0.4f), 0.16f, 1.0f, 8, Vector3.up, Steel);
            d.Cylinder(new Vector3(0.7f, 1.55f, -0.35f), 0.12f, 0.7f, 8, Vector3.up, Steel);
            d.Box(new Vector3(1.55f, 0.35f, 0.9f), new Vector3(0.5f, 0.55f, 0.7f), Trim);
            d.Box(new Vector3(0f, 0.45f, 1.15f), new Vector3(1.1f, 0.7f, 0.08f), Glass);
        }

        /// <summary>
        /// PK item 67: Waste Recycler. Square pad, a tall domed bio-digester tank and a shorter filtration tank with
        /// steel bands, a pipe manifold and risers between them, a pump skid, a control cabinet with a status lamp,
        /// and a vent stack. Fits inside a hex (about 4.5 m across).
        /// </summary>
        static void WasteRecycler(Draft d)
        {
            d.SquarePad(FoundationHalf(2.05f), 0.04f, 0.025f, Pit);
            // Bio-digester: tall tank with a domed roof.
            Vector3 dig = new Vector3(-0.62f, 0f, 0.18f);
            d.Cylinder(dig + new Vector3(0f, 0.14f, 0f), 0.78f, 0.2f, 20, Vector3.up, Steel);
            d.Cylinder(dig + new Vector3(0f, 0.95f, 0f), 0.68f, 1.45f, 24, Vector3.up, Hull);
            d.Cylinder(dig + new Vector3(0f, 0.62f, 0f), 0.71f, 0.08f, 24, Vector3.up, Trim);
            d.Cylinder(dig + new Vector3(0f, 1.32f, 0f), 0.71f, 0.08f, 24, Vector3.up, Trim);
            d.DomeCap(dig + new Vector3(0f, 1.67f, 0f), 0.68f, Vector3.up, 24, 6, Steel);
            d.Cylinder(dig + new Vector3(0f, 2.38f, 0f), 0.1f, 0.18f, 8, Vector3.up, Steel);
            // Filtration tank: shorter, flat top with a hatch.
            Vector3 filt = new Vector3(0.82f, 0f, -0.32f);
            d.Cylinder(filt + new Vector3(0f, 0.12f, 0f), 0.56f, 0.16f, 18, Vector3.up, Steel);
            d.Cylinder(filt + new Vector3(0f, 0.72f, 0f), 0.48f, 1.05f, 20, Vector3.up, Hull);
            d.Cylinder(filt + new Vector3(0f, 0.5f, 0f), 0.51f, 0.07f, 20, Vector3.up, Trim);
            d.Cylinder(filt + new Vector3(0f, 1.26f, 0f), 0.5f, 0.06f, 20, Vector3.up, Steel);
            d.Cylinder(filt + new Vector3(0.12f, 1.33f, 0.05f), 0.16f, 0.08f, 10, Vector3.up, Glass);
            // Overhead manifold from the digester to the filtration tank, with a valve wheel.
            d.Beam(dig + new Vector3(0.3f, 1.5f, -0.1f), filt + new Vector3(-0.2f, 1.5f, 0.05f), 0.11f, Steel);
            d.Cylinder(filt + new Vector3(-0.2f, 1.38f, 0.05f), 0.07f, 0.26f, 8, Vector3.up, Steel);
            d.Cylinder((dig + filt) * 0.5f + new Vector3(0.05f, 1.58f, -0.02f), 0.13f, 0.04f, 10, Vector3.up, Trim);
            // Ground-level return pipe and risers.
            d.Cylinder(new Vector3(0.1f, 0.2f, 0.95f), 0.07f, 1.9f, 8, Vector3.right, Steel);
            d.Cylinder(new Vector3(-0.85f, 0.42f, 0.95f), 0.07f, 0.45f, 8, Vector3.up, Steel);
            d.Cylinder(new Vector3(1.05f, 0.42f, 0.95f), 0.07f, 0.45f, 8, Vector3.up, Steel);
            d.Beam(new Vector3(-0.85f, 0.62f, 0.95f), dig + new Vector3(-0.1f, 0.62f, 0.55f), 0.1f, Steel);
            d.Beam(new Vector3(1.05f, 0.62f, 0.95f), filt + new Vector3(0.15f, 0.62f, 0.42f), 0.1f, Steel);
            // Pump skid at the front.
            d.Box(new Vector3(0.15f, 0.2f, 1.38f), new Vector3(0.9f, 0.32f, 0.5f), Steel);
            d.Cylinder(new Vector3(-0.05f, 0.5f, 1.38f), 0.17f, 0.42f, 12, Vector3.right, Hull);
            d.Box(new Vector3(0.42f, 0.5f, 1.38f), new Vector3(0.22f, 0.28f, 0.26f), Trim);
            // Control cabinet with status lamp, and a vent stack behind the filtration tank.
            d.Box(new Vector3(1.42f, 0.5f, 0.72f), new Vector3(0.42f, 0.92f, 0.3f), Steel);
            d.Box(new Vector3(1.42f, 0.78f, 0.88f), new Vector3(0.12f, 0.12f, 0.04f), Glass);
            d.Cylinder(new Vector3(1.42f, 1.02f, 0.72f), 0.06f, 0.12f, 8, Vector3.up, Trim);
            d.Cylinder(new Vector3(0.95f, 1.75f, -0.95f), 0.09f, 1.0f, 8, Vector3.up, Steel);
            d.Cylinder(new Vector3(0.95f, 2.27f, -0.95f), 0.13f, 0.06f, 8, Vector3.up, Trim);
        }

        static Mesh wasteRecyclerShared;

        /// <summary>PK item 67: shared Waste Recycler mesh.</summary>
        public static Mesh WasteRecyclerMesh
        {
            get
            {
                if (wasteRecyclerShared == null) wasteRecyclerShared = Build("Waste Recycler");
                return wasteRecyclerShared;
            }
        }

        /// <summary>
        /// PK item 67: the Waste Recycler prefab is a copy of the CO2 Collector, so swap its "Building Mesh"
        /// for the recycler tanks (placement ghost, build site, finished building and loaded saves).
        /// </summary>
        public static void ApplyWasteRecycler(UnityEngine.GameObject root)
        {
            if (root == null) return;
            foreach (var filter in root.GetComponentsInChildren<UnityEngine.MeshFilter>(true))
            {
                if (filter == null || filter.gameObject.name != "Building Mesh") continue;
                var mesh = WasteRecyclerMesh;
                if (mesh == null || filter.sharedMesh == mesh) continue;
                filter.sharedMesh = mesh;
            }
        }

        /// <summary>M85: Moderate Heater — hard-sci-fi thermal plant on a compact dark skid (no flat ground pad).</summary>
        static void ModerateHeater(Draft d)
        {
            // Compact dark structural skid and corner feet, sitting on the terrain.
            d.Box(new Vector3(-1.18f, 0.07f, 0.02f), new Vector3(0.20f, 0.14f, 2.55f), Pit);
            d.Box(new Vector3(1.18f, 0.07f, 0.02f), new Vector3(0.20f, 0.14f, 2.55f), Pit);
            d.Box(new Vector3(0f, 0.06f, -1.12f), new Vector3(2.55f, 0.12f, 0.20f), Pit);
            d.Box(new Vector3(0f, 0.06f, 1.16f), new Vector3(2.55f, 0.12f, 0.20f), Pit);
            d.Box(new Vector3(-1.18f, 0.10f, -1.12f), new Vector3(0.34f, 0.20f, 0.34f), Steel);
            d.Box(new Vector3(1.18f, 0.10f, -1.12f), new Vector3(0.34f, 0.20f, 0.34f), Steel);
            d.Box(new Vector3(-1.18f, 0.10f, 1.16f), new Vector3(0.34f, 0.20f, 0.34f), Steel);
            d.Box(new Vector3(1.18f, 0.10f, 1.16f), new Vector3(0.34f, 0.20f, 0.34f), Steel);

            // Modular main housing with weathered aerospace armor and ribbed panels.
            d.Box(new Vector3(-0.22f, 0.86f, -0.28f), new Vector3(2.05f, 1.42f, 1.48f), Steel);
            d.Box(new Vector3(-0.22f, 0.88f, 0.50f), new Vector3(1.82f, 1.12f, 0.07f), Hull);
            d.Box(new Vector3(-1.28f, 0.88f, -0.28f), new Vector3(0.07f, 1.12f, 1.22f), Hull);
            d.Box(new Vector3(0.84f, 0.88f, -0.28f), new Vector3(0.07f, 1.12f, 1.22f), Hull);
            for (int i = 0; i < 5; i++)
            {
                float x = -0.98f + i * 0.38f;
                d.Box(new Vector3(x, 0.88f, 0.55f), new Vector3(0.06f, 1.16f, 0.05f), Steel);
            }
            d.Box(new Vector3(-0.22f, 1.62f, -0.28f), new Vector3(2.22f, 0.12f, 1.64f), Steel);
            // Angled roof armor.
            d.OrientedBox(new Vector3(-0.22f, 1.78f, -0.62f), new Vector3(2.05f, 0.08f, 0.72f), Quaternion.Euler(-22f, 0f, 0f), Hull);
            d.OrientedBox(new Vector3(-0.22f, 1.78f, 0.08f), new Vector3(2.05f, 0.08f, 0.72f), Quaternion.Euler(22f, 0f, 0f), Hull);

            // Front radiator fin bank with warm amber glow between louvered fins.
            d.Box(new Vector3(-0.22f, 0.78f, 1.02f), new Vector3(1.95f, 1.05f, 0.10f), Pit);
            for (int i = 0; i < 8; i++)
            {
                float x = -1.08f + i * 0.25f;
                d.Box(new Vector3(x, 0.80f, 1.16f), new Vector3(0.055f, 0.98f, 0.34f), Steel);
                if (i < 7)
                    d.Box(new Vector3(x + 0.125f, 0.78f, 1.10f), new Vector3(0.10f, 0.72f, 0.06f), Trim);
            }
            for (int i = 0; i < 4; i++)
                d.Box(new Vector3(-0.22f, 0.42f + i * 0.24f, 1.32f), new Vector3(1.85f, 0.035f, 0.05f), Steel);

            // Twin heat-exchange stacks behind the housing, with bands and exhaust caps.
            d.Cylinder(new Vector3(-0.78f, 1.55f, -1.05f), 0.34f, 2.55f, 16, Vector3.up, Steel);
            d.Cylinder(new Vector3(0.42f, 1.55f, -1.05f), 0.34f, 2.55f, 16, Vector3.up, Steel);
            d.Cylinder(new Vector3(-0.78f, 1.15f, -1.05f), 0.38f, 0.08f, 16, Vector3.up, Trim);
            d.Cylinder(new Vector3(0.42f, 1.15f, -1.05f), 0.38f, 0.08f, 16, Vector3.up, Trim);
            d.Cylinder(new Vector3(-0.78f, 2.05f, -1.05f), 0.38f, 0.08f, 16, Vector3.up, Hull);
            d.Cylinder(new Vector3(0.42f, 2.05f, -1.05f), 0.38f, 0.08f, 16, Vector3.up, Hull);
            d.Cylinder(new Vector3(-0.78f, 2.90f, -1.05f), 0.40f, 0.14f, 16, Vector3.up, Trim);
            d.Cylinder(new Vector3(0.42f, 2.90f, -1.05f), 0.40f, 0.14f, 16, Vector3.up, Trim);
            d.Cylinder(new Vector3(-0.78f, 3.05f, -1.05f), 0.22f, 0.16f, 12, Vector3.up, Pit);
            d.Cylinder(new Vector3(0.42f, 3.05f, -1.05f), 0.22f, 0.16f, 12, Vector3.up, Pit);

            // Insulated manifold pipes from stacks into the housing, plus side intake/exhaust housings.
            d.Beam(new Vector3(-0.78f, 1.70f, -0.78f), new Vector3(-0.55f, 1.35f, -0.95f), 0.12f, Hull);
            d.Beam(new Vector3(0.42f, 1.70f, -0.78f), new Vector3(0.20f, 1.35f, -0.95f), 0.12f, Hull);
            d.Beam(new Vector3(-0.78f, 2.35f, -1.05f), new Vector3(0.42f, 2.35f, -1.05f), 0.11f, Steel);
            d.Box(new Vector3(1.22f, 0.62f, -0.15f), new Vector3(0.42f, 0.72f, 0.70f), Steel);
            d.Cylinder(new Vector3(1.22f, 1.05f, -0.15f), 0.16f, 0.18f, 10, Vector3.up, Trim);
            d.Box(new Vector3(-1.48f, 0.55f, 0.35f), new Vector3(0.36f, 0.62f, 0.55f), Steel);
            d.Cylinder(new Vector3(-1.48f, 0.55f, 0.68f), 0.14f, 0.16f, 10, Vector3.forward, Pit);

            // Status beacon.
            d.Cylinder(new Vector3(0.62f, 1.86f, 0.28f), 0.05f, 0.38f, 8, Vector3.up, Steel);
            d.Cylinder(new Vector3(0.62f, 2.10f, 0.28f), 0.09f, 0.12f, 8, Vector3.up, Trim);
        }

        /// <summary>M86: Water Pump — hard-sci-fi aquifer extraction station on a compact dark skid (no flat ground pad).</summary>
        static void WaterPump(Draft d)
        {
            // Compact dark metal skid and feet.
            d.Box(new Vector3(-1.15f, 0.07f, 0f), new Vector3(0.20f, 0.14f, 2.55f), Pit);
            d.Box(new Vector3(1.15f, 0.07f, 0f), new Vector3(0.20f, 0.14f, 2.55f), Pit);
            d.Box(new Vector3(0f, 0.06f, -1.12f), new Vector3(2.50f, 0.12f, 0.20f), Pit);
            d.Box(new Vector3(0f, 0.06f, 1.12f), new Vector3(2.50f, 0.12f, 0.20f), Pit);
            d.Box(new Vector3(-1.15f, 0.10f, -1.12f), new Vector3(0.32f, 0.20f, 0.32f), Steel);
            d.Box(new Vector3(1.15f, 0.10f, -1.12f), new Vector3(0.32f, 0.20f, 0.32f), Steel);
            d.Box(new Vector3(-1.15f, 0.10f, 1.12f), new Vector3(0.32f, 0.20f, 0.32f), Steel);
            d.Box(new Vector3(1.15f, 0.10f, 1.12f), new Vector3(0.32f, 0.20f, 0.32f), Steel);

            // Twin pressurized vertical buffer tanks with metallic bands and domed caps.
            Vector3 tA = new Vector3(-0.72f, 0f, -0.42f);
            Vector3 tB = new Vector3(0.62f, 0f, -0.55f);
            d.Cylinder(tA + new Vector3(0f, 0.22f, 0f), 0.58f, 0.18f, 18, Vector3.up, Steel);
            d.Cylinder(tA + new Vector3(0f, 1.05f, 0f), 0.50f, 1.55f, 20, Vector3.up, Hull);
            d.Cylinder(tA + new Vector3(0f, 0.62f, 0f), 0.54f, 0.08f, 20, Vector3.up, Steel);
            d.Cylinder(tA + new Vector3(0f, 1.28f, 0f), 0.54f, 0.08f, 20, Vector3.up, Steel);
            d.DomeCap(tA + new Vector3(0f, 1.82f, 0f), 0.50f, Vector3.up, 20, 6, Steel);
            d.Cylinder(tB + new Vector3(0f, 0.20f, 0f), 0.48f, 0.16f, 16, Vector3.up, Steel);
            d.Cylinder(tB + new Vector3(0f, 0.88f, 0f), 0.42f, 1.28f, 18, Vector3.up, Hull);
            d.Cylinder(tB + new Vector3(0f, 0.55f, 0f), 0.46f, 0.07f, 18, Vector3.up, Steel);
            d.Cylinder(tB + new Vector3(0f, 1.12f, 0f), 0.46f, 0.07f, 18, Vector3.up, Steel);
            d.DomeCap(tB + new Vector3(0f, 1.52f, 0f), 0.42f, Vector3.up, 18, 5, Steel);

            // Wellhead derrick and pump head at the front.
            d.Box(new Vector3(-0.05f, 0.28f, 0.85f), new Vector3(1.15f, 0.28f, 0.85f), Steel);
            d.Cylinder(new Vector3(-0.05f, 0.72f, 0.85f), 0.28f, 0.62f, 14, Vector3.up, Steel);
            d.Cylinder(new Vector3(-0.05f, 1.10f, 0.85f), 0.34f, 0.12f, 14, Vector3.up, Trim);
            d.Box(new Vector3(-0.42f, 1.35f, 0.55f), new Vector3(0.08f, 2.15f, 0.08f), Steel);
            d.Box(new Vector3(0.32f, 1.35f, 0.55f), new Vector3(0.08f, 2.15f, 0.08f), Steel);
            d.Box(new Vector3(-0.42f, 1.35f, 1.15f), new Vector3(0.08f, 2.15f, 0.08f), Steel);
            d.Box(new Vector3(0.32f, 1.35f, 1.15f), new Vector3(0.08f, 2.15f, 0.08f), Steel);
            d.Box(new Vector3(-0.05f, 2.42f, 0.85f), new Vector3(0.92f, 0.10f, 0.78f), Steel);
            d.Beam(new Vector3(-0.42f, 0.55f, 0.55f), new Vector3(0.32f, 1.55f, 0.55f), 0.05f, Steel);
            d.Beam(new Vector3(0.32f, 0.55f, 1.15f), new Vector3(-0.42f, 1.55f, 1.15f), 0.05f, Steel);
            d.Cylinder(new Vector3(-0.05f, 1.85f, 0.85f), 0.10f, 0.85f, 10, Vector3.up, Hull);
            d.Cylinder(new Vector3(-0.05f, 2.32f, 0.85f), 0.16f, 0.10f, 10, Vector3.up, Trim);

            // Insulated frost-lined piping from the pump head to both tanks.
            d.Beam(new Vector3(-0.05f, 0.95f, 0.55f), tA + new Vector3(0.15f, 1.15f, 0.35f), 0.12f, Hull);
            d.Beam(new Vector3(0.18f, 0.95f, 0.62f), tB + new Vector3(-0.10f, 1.05f, 0.32f), 0.12f, Hull);
            d.Cylinder(new Vector3(-0.05f, 0.55f, 0.15f), 0.09f, 1.55f, 8, Vector3.right, Steel);
            d.Beam(tA + new Vector3(0.42f, 0.85f, 0.05f), tB + new Vector3(-0.36f, 0.78f, 0.02f), 0.10f, Steel);
            d.Cylinder(new Vector3(-0.05f, 1.02f, 0.42f), 0.12f, 0.05f, 10, Vector3.up, Trim);

            // Control cabinet with a cyan/blue status strip.
            d.Box(new Vector3(1.28f, 0.62f, 0.72f), new Vector3(0.42f, 1.05f, 0.32f), Steel);
            d.Box(new Vector3(1.28f, 0.78f, 0.90f), new Vector3(0.26f, 0.08f, 0.04f), Glass);
            d.Box(new Vector3(1.28f, 0.58f, 0.90f), new Vector3(0.18f, 0.16f, 0.04f), Glass);
            d.Cylinder(new Vector3(1.28f, 1.22f, 0.72f), 0.05f, 0.16f, 8, Vector3.up, Glass);
        }

        /// <summary>
        /// HGW-340: Outdoor Farm — grounded hard-sci-fi open-air Martian agricultural plot:
        /// dark steel perimeter curb, 4 raised cultivated loam soil beds, drip-irrigation header tank & lines,
        /// solar moisture sensor, and dense green crop rows rising directly from the soil (no floating parts).
        /// </summary>
        static void OutdoorFarm(Draft d)
        {
            // Grounded low-profile galvanized steel perimeter curb (fits neatly inside 1.82m hex half-size).
            d.Box(new Vector3(0f, 0.05f, -1.58f), new Vector3(3.36f, 0.10f, 0.12f), Steel);
            d.Box(new Vector3(0f, 0.05f,  1.58f), new Vector3(3.36f, 0.10f, 0.12f), Steel);
            d.Box(new Vector3(-1.62f, 0.05f, 0f), new Vector3(0.12f, 0.10f, 3.04f), Steel);
            d.Box(new Vector3( 1.62f, 0.05f, 0f), new Vector3(0.12f, 0.10f, 3.04f), Steel);

            // Corner anchor posts grounded at y = 0.
            float[] cx = { -1.58f, 1.58f };
            float[] cz = { -1.54f, 1.54f };
            for (int ix = 0; ix < 2; ix++)
            for (int iz = 0; iz < 2; iz++)
                d.Box(new Vector3(cx[ix], 0.18f, cz[iz]), new Vector3(0.14f, 0.36f, 0.14f), Steel);

            // Drip-irrigation header tank & control manifold along the back edge (z = -1.32).
            d.Box(new Vector3(-1.12f, 0.26f, -1.28f), new Vector3(0.68f, 0.52f, 0.42f), Steel);
            d.Cylinder(new Vector3(-1.12f, 0.62f, -1.28f), 0.26f, 0.58f, 14, Vector3.right, Hull);
            d.Cylinder(new Vector3(0.15f, 0.16f, -1.36f), 0.05f, 2.70f, 8, Vector3.right, Steel);
            // Compact solar moisture sensor post at front-right corner.
            d.Cylinder(new Vector3(1.36f, 0.45f, -1.28f), 0.04f, 0.90f, 8, Vector3.up, Steel);
            d.Box(new Vector3(1.36f, 0.88f, -1.28f), new Vector3(0.32f, 0.06f, 0.24f), Glass);

            // 4 raised cultivated loam soil beds with drip-irrigation pipes and lush green crop rows.
            float[] rowX = { -1.08f, -0.36f, 0.36f, 1.08f };
            for (int r = 0; r < rowX.Length; r++)
            {
                float x = rowX[r];
                // Grounded cultivated dark loam berm (y = 0..0.18).
                d.Box(new Vector3(x, 0.09f, 0.14f), new Vector3(0.50f, 0.18f, 2.52f), Pit);
                // Thin steel drip-irrigation line along the center of each bed.
                d.Cylinder(new Vector3(x, 0.19f, 0.05f), 0.025f, 2.68f, 6, Vector3.forward, Steel);
                // Dense green crop foliage clusters seated directly into the soil berm.
                for (int k = 0; k < 6; k++)
                {
                    float z = -0.92f + k * 0.42f;
                    float h = 0.24f + ((r + k) % 3) * 0.05f;
                    d.Box(new Vector3(x - 0.12f, 0.16f + h * 0.5f, z), new Vector3(0.20f, h, 0.28f), Trim);
                    d.Box(new Vector3(x + 0.12f, 0.16f + h * 0.45f, z + 0.08f), new Vector3(0.19f, h * 0.9f, 0.26f), Trim);
                }
            }
        }

        static Mesh moderateHeaterShared;
        static Mesh waterPumpShared;
        static Mesh outdoorFarmShared;
        static Material outdoorFarmCropMat;
        static Material outdoorFarmSoilMat;

        public static Mesh ModerateHeaterMesh => moderateHeaterShared ??= Build("Moderate Heater");
        public static Mesh WaterPumpMesh => waterPumpShared ??= Build("Water Pump");
        static Mesh hydroponicsShared;
        static UnityEngine.Material hydroponicsLedMat;
        static UnityEngine.Material hydroponicsGlassMat;

        static void Hydroponics(Draft d)
        {
            // HGW-423: Crisp pressurized LED Hydroponics bay — concrete foundation pad, pressurized white/navy module,
            // arched glass grow-vault roof, twin illuminated LED vertical rack banks, nutrient tank & front airlock.
            d.Box(new Vector3(0f, 0.14f, 0f), new Vector3(4.6f, 0.28f, 3.8f), Steel);
            d.Box(new Vector3(0f, 0.85f, 0f), new Vector3(4.0f, 1.15f, 3.1f), Hull);
            d.Box(new Vector3(-0.95f, 1.55f, 0f), new Vector3(1.1f, 0.55f, 2.5f), Trim);
            d.Box(new Vector3(0.95f, 1.55f, 0f), new Vector3(1.1f, 0.55f, 2.5f), Trim);
            for (int i = -1; i <= 1; i++)
                d.Box(new Vector3(0f, 1.88f, i * 1.0f), new Vector3(3.8f, 0.16f, 0.18f), Steel);
            d.Cylinder(new Vector3(2.15f, 0.9f, -0.7f), 0.42f, 1.45f, 12, Vector3.up, Steel);
            d.Box(new Vector3(0f, 0.62f, 1.82f), new Vector3(1.15f, 0.96f, 0.62f), Steel);
            d.Box(new Vector3(0f, 0.55f, 2.15f), new Vector3(0.72f, 0.82f, 0.08f), Pit);
        }

        public static Mesh HydroponicsMesh => hydroponicsShared ??= Build("Hydroponics");

        static Mesh qrfStationShared;
        static UnityEngine.Material qrfStationNavyMat;
        static UnityEngine.Material qrfStationAmberMat;
        static UnityEngine.Material qrfStationSteelMat;
        static UnityEngine.Material qrfStationPitMat;

        static void QrfStation(Draft d)
        {
            // HGW-425: QRF Station, the fire station for Quick Reaction Force teams. Concrete apron, navy garage with an
            // amber-framed open bay, a pressurized rover parked in the bay, an amber hopper pad with an H, and a radio
            // mast with an amber beacon. Navy and amber palette.
            d.Box(new Vector3(0f, 0.12f, 0f), new Vector3(4.6f, 0.24f, 3.9f), Steel);
            // Garage
            d.Box(new Vector3(-0.55f, 1.02f, -0.45f), new Vector3(3.1f, 1.6f, 2.5f), Hull);
            d.Box(new Vector3(-0.55f, 1.9f, -0.45f), new Vector3(3.3f, 0.16f, 2.7f), Trim);
            // Open bay mouth facing +Z, amber frame
            d.Box(new Vector3(-0.55f, 0.82f, 0.82f), new Vector3(2.1f, 1.2f, 0.1f), Pit);
            d.Box(new Vector3(-1.68f, 0.9f, 0.86f), new Vector3(0.16f, 1.4f, 0.12f), Trim);
            d.Box(new Vector3(0.58f, 0.9f, 0.86f), new Vector3(0.16f, 1.4f, 0.12f), Trim);
            d.Box(new Vector3(-0.55f, 1.56f, 0.86f), new Vector3(2.42f, 0.14f, 0.12f), Trim);
            // Side door and amber stripe on the garage flank
            d.Box(new Vector3(-0.55f, 0.72f, -1.72f), new Vector3(0.6f, 0.95f, 0.06f), Pit);
            d.Box(new Vector3(-0.55f, 1.45f, -1.72f), new Vector3(3.1f, 0.12f, 0.05f), Trim);
            // Pressurized rover parked at the bay mouth: HGW-429 replaces the procedural block rover (hull, cabin, six wheels)
            // with the accepted veh_qrf_rescue_rover model, attached by QrfRescueRoverVisual at the same spot (-0.55, 1.25).
            // Hopper pad: amber disc with a dark H
            d.Cylinder(new Vector3(1.55f, 0.27f, 0.95f), 0.78f, 0.06f, 20, Vector3.up, Trim);
            d.Box(new Vector3(1.33f, 0.31f, 0.95f), new Vector3(0.1f, 0.02f, 0.7f), Pit);
            d.Box(new Vector3(1.77f, 0.31f, 0.95f), new Vector3(0.1f, 0.02f, 0.7f), Pit);
            d.Box(new Vector3(1.55f, 0.31f, 0.95f), new Vector3(0.44f, 0.02f, 0.1f), Pit);
            // Radio mast with amber beacon and a small dish
            d.Cylinder(new Vector3(-1.85f, 2.05f, -1.35f), 0.07f, 3.6f, 8, Vector3.up, Steel);
            d.Box(new Vector3(-1.85f, 3.92f, -1.35f), new Vector3(0.24f, 0.22f, 0.24f), Trim);
            d.Beam(new Vector3(-1.85f, 3.2f, -1.35f), new Vector3(-1.35f, 3.45f, -1.05f), 0.05f, Steel);
            d.Cylinder(new Vector3(-1.3f, 3.48f, -1.02f), 0.2f, 0.06f, 12, new Vector3(0.6f, 0.3f, 0.4f), Trim);
        }

        static Mesh foundryShared;
        static void Foundry(Draft d)
        {
            // HGW-431: industrial 3D-printing Foundry - heavy navy gantry hall, twin print rails, amber smelter furnace bay, regolith hopper.
            d.Box(new Vector3(0f, 0.25f, 0f), new Vector3(7.6f, 0.5f, 6.2f), Steel);
            d.Box(new Vector3(-0.6f, 2.0f, 0f), new Vector3(5.4f, 3.0f, 4.8f), Hull);
            d.Box(new Vector3(2.4f, 1.5f, 0.8f), new Vector3(1.8f, 2.2f, 2.0f), Trim);
            d.Box(new Vector3(2.4f, 1.4f, -1.4f), new Vector3(1.6f, 1.8f, 1.6f), Steel);
            d.Box(new Vector3(-0.6f, 3.8f, 1.8f), new Vector3(5.6f, 0.35f, 0.35f), Trim);
            d.Box(new Vector3(-0.6f, 3.8f, -1.8f), new Vector3(5.6f, 0.35f, 0.35f), Trim);
        }

        public static Mesh FoundryMesh => foundryShared ??= Build("Foundry");

        public static void ApplyFoundry(UnityEngine.GameObject root)
        {
            if (root == null) return;
            var navy = EnsureFarmMat(ref qrfStationNavyMat, "QrfStationNavy", new Color(0.07f, 0.12f, 0.26f), 0.4f);
            var amber = EnsureFarmMat(ref qrfStationAmberMat, "QrfStationAmber", new Color(0.96f, 0.64f, 0.16f), 0.45f);
            var steel = EnsureFarmMat(ref qrfStationSteelMat, "QrfStationSteel", new Color(0.42f, 0.45f, 0.5f), 0.3f);
            foreach (var filter in root.GetComponentsInChildren<UnityEngine.MeshFilter>(true))
            {
                if (filter == null || filter.gameObject.name != "Building Mesh") continue;
                var mesh = FoundryMesh;
                if (mesh != null && filter.sharedMesh != mesh) filter.sharedMesh = mesh;
                var mr = filter.GetComponent<UnityEngine.MeshRenderer>();
                if (mr != null && mr.sharedMaterials != null && mr.sharedMaterials.Length >= 5)
                {
                    var mats = mr.sharedMaterials;
                    if (navy != null) mats[Hull] = navy;
                    if (steel != null) mats[Steel] = steel;
                    if (amber != null) mats[Trim] = amber;
                    mr.sharedMaterials = mats;
                }
            }
            FoundryModelVisual.Ensure(root); // HGW-431: finished Blender Foundry replaces the procedural placeholder
        }

        public static Mesh QrfStationMesh => qrfStationShared ??= Build("QRF Station");

        public static void ApplyQrfStation(UnityEngine.GameObject root)
        {
            if (root == null) return;
            var navy = EnsureFarmMat(ref qrfStationNavyMat, "QrfStationNavy", new Color(0.07f, 0.12f, 0.26f), 0.4f);
            var amber = EnsureFarmMat(ref qrfStationAmberMat, "QrfStationAmber", new Color(0.96f, 0.64f, 0.16f), 0.45f);
            var steel = EnsureFarmMat(ref qrfStationSteelMat, "QrfStationSteel", new Color(0.42f, 0.45f, 0.5f), 0.3f);
            var pit = EnsureFarmMat(ref qrfStationPitMat, "QrfStationBay", new Color(0.05f, 0.05f, 0.07f), 0.2f);
            foreach (var filter in root.GetComponentsInChildren<UnityEngine.MeshFilter>(true))
            {
                if (filter == null || filter.gameObject.name != "Building Mesh") continue;
                var mesh = QrfStationMesh;
                if (mesh != null && filter.sharedMesh != mesh)
                    filter.sharedMesh = mesh;
                var mr = filter.GetComponent<UnityEngine.MeshRenderer>();
                if (mr != null && mr.sharedMaterials != null && mr.sharedMaterials.Length >= 5)
                {
                    var mats = mr.sharedMaterials;
                    if (navy != null) mats[Hull] = navy;
                    if (steel != null) mats[Steel] = steel;
                    if (pit != null) mats[Pit] = pit;
                    if (amber != null) mats[Trim] = amber;
                    mr.sharedMaterials = mats;
                }
            }
            // The FMV pass swaps unknown buildings to the generic quonset shell and disables the procedural mesh; show ours.
            foreach (var filter in root.GetComponentsInChildren<UnityEngine.MeshFilter>(true))
            {
                if (filter == null) continue;
                if (filter.gameObject.name == "Building Mesh")
                {
                    var mr = filter.GetComponent<UnityEngine.MeshRenderer>();
                    if (mr != null) mr.enabled = true;
                    filter.gameObject.SetActive(true);
                }
                else if (filter.gameObject.name.StartsWith("age1_quonset", System.StringComparison.OrdinalIgnoreCase))
                {
                    var mr = filter.GetComponent<UnityEngine.MeshRenderer>();
                    if (mr != null) mr.enabled = false;
                }
            }
            foreach (var tr in root.GetComponentsInChildren<UnityEngine.Transform>(true))
                if (tr != null && tr.name == "MarsCustomBuildingVisual")
                    foreach (var rr in tr.GetComponentsInChildren<UnityEngine.Renderer>(true))
                        if (rr != null) rr.enabled = false;
            foreach (var tmp in root.GetComponentsInChildren<TMPro.TMP_Text>(true))
                if (tmp != null) tmp.text = "QRF STATION";
            QrfStationModelVisual.Ensure(root); // HGW-427: finished Blender Age I inflatable QRF Station replaces the procedural placeholder
            QrfRescueRoverVisual.Ensure(root); // HGW-429: accepted QRF rescue rover parked at the bay
        }

        public static void ApplyHydroponics(UnityEngine.GameObject root)
        {
            if (root == null) return;
            var ledMat = EnsureFarmMat(ref hydroponicsLedMat, "HydroponicsLED", new Color(0.28f, 0.86f, 0.48f), 0.45f);
            var hullMat = EnsureFarmMat(ref hydroponicsGlassMat, "HydroponicsHull", new Color(0.82f, 0.87f, 0.92f), 0.35f);
            foreach (var filter in root.GetComponentsInChildren<UnityEngine.MeshFilter>(true))
            {
                if (filter == null || filter.gameObject.name != "Building Mesh") continue;
                var mesh = HydroponicsMesh;
                if (mesh != null && filter.sharedMesh != mesh)
                    filter.sharedMesh = mesh;
                var mr = filter.GetComponent<UnityEngine.MeshRenderer>();
                if (mr != null && mr.sharedMaterials != null && mr.sharedMaterials.Length >= 5)
                {
                    var mats = mr.sharedMaterials;
                    if (hullMat != null) mats[Hull] = hullMat;
                    if (ledMat != null) mats[Trim] = ledMat;
                    mr.sharedMaterials = mats;
                }
            }
            foreach (var tmp in root.GetComponentsInChildren<TMPro.TMP_Text>(true))
                if (tmp != null) tmp.text = "HYDROPONICS";
            HydroponicsModelVisual.Ensure(root); // HGW-427: finished Blender Age I inflatable Hydroponics replaces the procedural placeholder
        }

        public static Mesh OutdoorFarmMesh => outdoorFarmShared ??= Build("Outdoor Farm");

        static Material EnsureFarmMat(ref Material slot, string name, Color color, float smoothness)
        {
            if (slot != null) return slot;
            var mat = GameDevTV.RTS.Utilities.TTShader.CreateLit(name);
            if (mat == null) return null;
            mat.hideFlags = HideFlags.HideAndDontSave;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            slot = mat;
            return slot;
        }

        public static void ApplyOutdoorFarm(UnityEngine.GameObject root)
        {
            if (root == null) return;
            var cropMat = EnsureFarmMat(ref outdoorFarmCropMat, "OutdoorFarmCrop", new Color(0.18f, 0.46f, 0.16f), 0.22f);
            var soilMat = EnsureFarmMat(ref outdoorFarmSoilMat, "OutdoorFarmLoam", new Color(0.20f, 0.13f, 0.08f), 0.10f);
            foreach (var filter in root.GetComponentsInChildren<UnityEngine.MeshFilter>(true))
            {
                if (filter == null || filter.gameObject.name != "Building Mesh") continue;
                var mesh = OutdoorFarmMesh;
                if (mesh != null && filter.sharedMesh != mesh)
                    filter.sharedMesh = mesh;
                var mr = filter.GetComponent<UnityEngine.MeshRenderer>();
                if (mr != null && mr.sharedMaterials != null && mr.sharedMaterials.Length >= 5)
                {
                    var mats = mr.sharedMaterials;
                    if (soilMat != null) mats[Pit] = soilMat;
                    if (cropMat != null) mats[Trim] = cropMat;
                    mr.sharedMaterials = mats;
                }
            }
            foreach (var tmp in root.GetComponentsInChildren<TMPro.TMP_Text>(true))
                if (tmp != null) tmp.text = "OUTDOOR FARM";
        }

        public static void ApplyModerateHeater(UnityEngine.GameObject root)
        {
            if (root == null) return;
            foreach (var filter in root.GetComponentsInChildren<UnityEngine.MeshFilter>(true))
            {
                if (filter == null || filter.gameObject.name != "Building Mesh") continue;
                var mesh = ModerateHeaterMesh;
                if (mesh == null || filter.sharedMesh == mesh) continue;
                filter.sharedMesh = mesh;
            }
            foreach (var tmp in root.GetComponentsInChildren<TMPro.TMP_Text>(true))
                if (tmp != null) tmp.text = "MODERATE HEATER";
        }

        public static void ApplyWaterPump(UnityEngine.GameObject root)
        {
            if (root == null) return;
            foreach (var filter in root.GetComponentsInChildren<UnityEngine.MeshFilter>(true))
            {
                if (filter == null || filter.gameObject.name != "Building Mesh") continue;
                var mesh = WaterPumpMesh;
                if (mesh == null || filter.sharedMesh == mesh) continue;
                filter.sharedMesh = mesh;
            }
            foreach (var tmp in root.GetComponentsInChildren<TMPro.TMP_Text>(true))
                if (tmp != null) tmp.text = "WATER PUMP";
        }

        static void ImportLaser(Draft d)
        {
            d.SquarePad(FoundationHalf(2.05f), 0.04f, 0.025f, Hull); // Item 50: square foundation pad (was a round disc)
            d.Ring(0.08f, 1.15f, 1.55f, 20, Steel);
            d.Box(new Vector3(0f, 0.55f, -1.15f), new Vector3(1.3f, 0.7f, 0.7f), Hull);
            d.Beam(new Vector3(-0.7f, 0.35f, -0.7f), new Vector3(0.15f, 1.15f, 0.35f), 0.07f, Steel);
            d.Beam(new Vector3(0.7f, 0.35f, -0.7f), new Vector3(0.15f, 1.15f, 0.35f), 0.07f, Steel);
            d.Disc(new Vector3(0.35f, 1.2f, 0.55f), 0.42f, 0f, 12, Trim);
            d.Box(new Vector3(1.2f, 0.35f, 0.85f), new Vector3(0.7f, 0.5f, 0.55f), Steel);
        }

        static void Condenser(Draft d)
        {
            d.Box(new Vector3(0f, 0.05f, 0f), new Vector3(3.8f, 0.1f, 2.4f), Hull);
            for (int i = 0; i < 7; i++)
            {
                float x = -1.35f + i * 0.45f;
                d.Box(new Vector3(x, 0.7f, 0f), new Vector3(0.08f, 1.15f, 1.5f), Steel);
            }
            d.Box(new Vector3(0f, 0.35f, 0.95f), new Vector3(3.0f, 0.16f, 0.16f), Trim);
            d.Cylinder(new Vector3(1.55f, 0.45f, -0.7f), 0.32f, 0.7f, 10, Vector3.up, Steel);
        }

        static void Commons(Draft d)
        {
            d.Box(new Vector3(0f, 0.04f, 0f), new Vector3(4.0f, 0.08f, 3.2f), Hull);
            d.Box(new Vector3(-1.15f, 0.22f, -0.7f), new Vector3(0.9f, 0.28f, 0.9f), Pit);
            d.Box(new Vector3(1.15f, 0.22f, -0.7f), new Vector3(0.9f, 0.28f, 0.9f), Pit);
            d.Box(new Vector3(0f, 0.22f, 0.85f), new Vector3(1.4f, 0.28f, 0.7f), Pit);
            d.Box(new Vector3(-1.15f, 0.42f, -0.7f), new Vector3(0.55f, 0.16f, 0.55f), Trim);
            d.Box(new Vector3(1.15f, 0.42f, -0.7f), new Vector3(0.55f, 0.16f, 0.55f), Trim);
            d.Box(new Vector3(0f, 0.42f, 0.85f), new Vector3(0.9f, 0.16f, 0.4f), Trim);
            d.Box(new Vector3(-1.3f, 0.85f, 0.2f), new Vector3(0.08f, 1.4f, 0.08f), Steel);
            d.Box(new Vector3(1.3f, 0.85f, 0.2f), new Vector3(0.08f, 1.4f, 0.08f), Steel);
            d.Box(new Vector3(0f, 1.55f, 0.2f), new Vector3(2.8f, 0.06f, 1.6f), Steel);
        }

        static void Apartments(Draft d)
        {
            d.Box(new Vector3(0f, 0.15f, 0f), new Vector3(3.6f, 0.3f, 2.8f), Hull);
            d.Box(new Vector3(0f, 0.7f, -0.15f), new Vector3(3.2f, 0.85f, 2.2f), Steel);
            d.Box(new Vector3(0f, 1.18f, -0.15f), new Vector3(3.4f, 0.14f, 2.4f), Hull);
            d.Box(new Vector3(0f, 0.15f, 1.35f), new Vector3(1.1f, 0.2f, 0.9f), Pit);
            for (int row = 0; row < 2; row++)
            for (int col = 0; col < 3; col++)
            {
                d.Box(new Vector3(-0.9f + col * 0.9f, 0.5f + row * 0.42f, 0.96f),
                    new Vector3(0.38f, 0.22f, 0.06f), Glass);
            }
        }

        static void Subglacial(Draft d)
        {
            d.SquarePad(FoundationHalf(1.80f), 0.06f, 0.025f, Pit);
            d.Box(new Vector3(0f, 0.18f, 0f), new Vector3(3.15f, 0.20f, 2.45f), Steel);
            LatticeDrillMast(d, new Vector3(-0.40f, 0.28f, 0f), 0.44f, 0.22f, 3.25f, 4);
            // Insulated thermal melt-water tanks + heat-exchanger box
            d.Cylinder(new Vector3(0.95f, 0.78f, 0.55f), 0.36f, 1.15f, 14, Vector3.up, Hull);
            d.Cylinder(new Vector3(0.95f, 0.78f, -0.45f), 0.36f, 1.15f, 14, Vector3.up, Hull);
            d.Box(new Vector3(0.95f, 0.55f, 0.05f), new Vector3(0.55f, 0.62f, 0.52f), Steel);
            d.Beam(new Vector3(-0.08f, 0.92f, 0.25f), new Vector3(0.95f, 0.92f, 0.55f), 0.07f, Trim);
            d.Beam(new Vector3(0.95f, 1.25f, 0.55f), new Vector3(0.95f, 1.25f, -0.45f), 0.06f, Steel);
        }

        static void Greenhouse(Draft d)
        {
            d.SquarePad(FoundationHalf(1.82f), 0.06f, 0.025f, Pit);
            // Concrete/steel stem wall perimeter
            d.Box(new Vector3(0f, 0.22f, 0f), new Vector3(3.45f, 0.32f, 2.15f), Hull);
            // Translucent matte-tinted vaulted canopy
            d.Box(new Vector3(0f, 0.80f, 0f), new Vector3(3.25f, 0.86f, 1.92f), Glass);
            d.Box(new Vector3(0f, 1.28f, 0f), new Vector3(3.20f, 0.20f, 1.38f), Glass);
            // Visible geodesic/truss arched frame ribs + longitudinal purlins + diagonal braces
            const int bays = 5;
            for (int i = 0; i <= bays; i++)
            {
                float x = -1.62f + i * (3.24f / bays);
                Vector3 lb = new Vector3(x, 0.36f, -0.98f);
                Vector3 lm = new Vector3(x, 1.22f, -0.96f);
                Vector3 lt = new Vector3(x, 1.42f, -0.66f);
                Vector3 rt = new Vector3(x, 1.42f, 0.66f);
                Vector3 rm = new Vector3(x, 1.22f, 0.96f);
                Vector3 rb = new Vector3(x, 0.36f, 0.98f);
                d.Beam(lb, lm, 0.055f, Steel);
                d.Beam(lm, lt, 0.055f, Steel);
                d.Beam(lt, rt, 0.055f, Steel);
                d.Beam(rt, rm, 0.055f, Steel);
                d.Beam(rm, rb, 0.055f, Steel);
                if (i < bays)
                {
                    float nx = -1.62f + (i + 1) * (3.24f / bays);
                    d.Beam(lm, new Vector3(nx, 1.22f, -0.96f), 0.04f, Steel);
                    d.Beam(rm, new Vector3(nx, 1.22f, 0.96f), 0.04f, Steel);
                    d.Beam(lt, new Vector3(nx, 1.42f, -0.66f), 0.04f, Steel);
                    d.Beam(rt, new Vector3(nx, 1.42f, 0.66f), 0.04f, Steel);
                    // Diagonal geodesic wind-bracing
                    d.Beam(lb, new Vector3(nx, 1.22f, -0.96f), 0.028f, Steel);
                    d.Beam(rb, new Vector3(nx, 1.22f, 0.96f), 0.028f, Steel);
                }
            }
            // End airlock vestibule & side water reclamation tank
            d.Box(new Vector3(1.80f, 0.56f, 0f), new Vector3(0.45f, 0.85f, 0.78f), Steel);
            d.Box(new Vector3(2.03f, 0.52f, 0f), new Vector3(0.05f, 0.68f, 0.48f), Pit);
            d.Cylinder(new Vector3(-1.35f, 0.52f, -1.25f), 0.24f, 0.72f, 12, Vector3.up, Hull);
            d.Box(new Vector3(0f, 1.46f, 0f), new Vector3(2.2f, 0.06f, 0.14f), Trim);
        }

        /// <summary>HGW-346: Continuous low-profile rows of dark navy photovoltaic panels on angled steel truss frames.</summary>
        static void SolarArray(Draft d)
        {
            d.SquarePad(FoundationHalf(1.82f), 0.04f, 0.025f, Pit);
            // 3 continuous low-profile rows of angled PV panels
            float[] rowZ = { -1.12f, 0.0f, 1.12f };
            Quaternion tilt = Quaternion.Euler(22f, 0f, 0f);
            for (int r = 0; r < rowZ.Length; r++)
            {
                float z = rowZ[r];
                // Grounded concrete/steel rail sleeper
                d.Box(new Vector3(0f, 0.07f, z), new Vector3(3.30f, 0.08f, 0.22f), Steel);
                // 4 angled steel A-frame truss supports along each row
                for (int k = 0; k < 4; k++)
                {
                    float x = -1.35f + k * 0.90f;
                    d.Beam(new Vector3(x, 0.08f, z - 0.18f), new Vector3(x, 0.62f, z - 0.06f), 0.045f, Steel);
                    d.Beam(new Vector3(x, 0.08f, z + 0.18f), new Vector3(x, 0.48f, z + 0.06f), 0.045f, Steel);
                    d.Beam(new Vector3(x, 0.34f, z - 0.12f), new Vector3(x, 0.34f, z + 0.12f), 0.032f, Steel);
                }
                // Longitudinal steel torque tube
                d.Cylinder(new Vector3(0f, 0.56f, z), 0.035f, 3.25f, 8, Vector3.right, Steel);
                // Continuous dark navy-blue photovoltaic panel bank (steel bezel + PV glass face)
                d.OrientedBox(new Vector3(0f, 0.62f, z), new Vector3(3.36f, 0.045f, 0.78f), tilt, Steel);
                d.OrientedBox(new Vector3(0f, 0.648f, z), new Vector3(3.26f, 0.025f, 0.70f), tilt, Glass);
                // Thin steel seam dividers across the continuous panel bank
                for (int p = -2; p <= 2; p++)
                    d.OrientedBox(new Vector3(p * 0.65f, 0.652f, z), new Vector3(0.028f, 0.03f, 0.74f), tilt, Steel);
            }
            // Utility power inverter cabinet + amber hazard trim + cable conduit linking rows
            d.Box(new Vector3(1.56f, 0.38f, -0.56f), new Vector3(0.38f, 0.62f, 0.52f), Hull);
            d.Box(new Vector3(1.56f, 0.66f, -0.56f), new Vector3(0.40f, 0.06f, 0.54f), Trim);
            d.Box(new Vector3(1.52f, 0.10f, 0f), new Vector3(0.10f, 0.08f, 2.35f), Steel);
            // HGW-370: Tall open-lattice "flower/umbrella" circular solar collector tower beside the ground array
            var twr = new Vector3(-1.38f, 0.06f, -1.25f);
            for (int leg = 0; leg < 4; leg++)
            {
                float a = leg * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                d.Beam(twr + new Vector3(Mathf.Cos(a) * 0.22f, 0f, Mathf.Sin(a) * 0.22f),
                       twr + new Vector3(Mathf.Cos(a) * 0.10f, 2.55f, Mathf.Sin(a) * 0.10f), 0.042f, Steel);
            }
            d.Cylinder(twr + new Vector3(0f, 2.62f, 0f), 0.20f, 0.18f, 10, Vector3.up, Hull);
            d.Disc(twr + new Vector3(0f, 2.74f, 0f), 1.05f, 0.10f, 12, Glass);
            d.Ring(twr.y + 2.72f, 0.98f, 1.08f, 12, Steel);
        }

        static void SectorCommand(Draft d)
        {
            d.Box(new Vector3(0f, 0.08f, 0f), new Vector3(4.0f, 0.16f, 3.0f), Hull);
            d.Box(new Vector3(-0.4f, 0.7f, 0f), new Vector3(2.2f, 1.1f, 1.8f), Steel);
            d.Box(new Vector3(1.15f, 0.45f, 0.35f), new Vector3(1.1f, 0.6f, 1.3f), Hull);
            d.Box(new Vector3(-0.4f, 0.7f, 0.92f), new Vector3(1.2f, 0.4f, 0.06f), Glass);
            d.Cylinder(new Vector3(1.35f, 1.15f, -0.7f), 0.06f, 1.1f, 6, Vector3.up, Steel);
            d.Disc(new Vector3(1.55f, 1.55f, -0.55f), 0.28f, 0f, 10, Trim);
        }

        static void Spreader(Draft d)
        {
            d.Box(new Vector3(0f, 0.28f, 0.35f), new Vector3(2.6f, 0.35f, 1.3f), Steel);
            d.Box(new Vector3(-1.15f, 0.18f, 0.85f), new Vector3(1.1f, 0.22f, 0.28f), Pit);
            d.Box(new Vector3(-1.15f, 0.18f, -0.15f), new Vector3(1.1f, 0.22f, 0.28f), Pit);
            d.Box(new Vector3(0.9f, 0.18f, 0.85f), new Vector3(0.8f, 0.22f, 0.28f), Pit);
            d.Box(new Vector3(0.9f, 0.18f, -0.15f), new Vector3(0.8f, 0.22f, 0.28f), Pit);
            d.Cylinder(new Vector3(-0.2f, 0.75f, 0.35f), 0.42f, 1.5f, 12, Vector3.right, Hull);
            d.Box(new Vector3(0.3f, 0.55f, -0.85f), new Vector3(2.4f, 0.08f, 0.08f), Trim);
            d.Box(new Vector3(-0.7f, 0.4f, -0.85f), new Vector3(0.08f, 0.25f, 0.08f), Trim);
            d.Box(new Vector3(1.2f, 0.4f, -0.85f), new Vector3(0.08f, 0.25f, 0.08f), Trim);
        }

        static void Shield(Draft d)
        {
            d.SquarePad(FoundationHalf(1.82f), 0.06f, 0.025f, Pit);
            // Heavy industrial grating skid
            d.Box(new Vector3(0f, 0.14f, 0f), new Vector3(3.2f, 0.14f, 2.9f), Steel);
            // Ribbed central containment cylinder
            d.Cylinder(new Vector3(-0.35f, 0.88f, 0f), 0.72f, 1.35f, 12, Vector3.up, Hull);
            d.Cylinder(new Vector3(-0.35f, 1.62f, 0f), 0.56f, 0.22f, 12, Vector3.up, Steel);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                d.Box(new Vector3(-0.35f + Mathf.Cos(a) * 0.74f, 0.88f, Mathf.Sin(a) * 0.74f),
                    new Vector3(0.10f, 1.32f, 0.14f), Steel, a);
            }
            // Boxy heat-exchanger enclosure & vertical finned radiator panels
            d.Box(new Vector3(0.92f, 0.62f, 0.48f), new Vector3(0.92f, 0.85f, 1.05f), Hull);
            d.Box(new Vector3(0.92f, 0.96f, 0.48f), new Vector3(0.96f, 0.08f, 1.08f), Trim);
            for (int i = 0; i < 4; i++)
                d.Box(new Vector3(0.62f + i * 0.26f, 0.88f, -0.78f), new Vector3(0.08f, 1.32f, 0.88f), Steel);
            // External coolant piping manifolds
            d.Beam(new Vector3(0.28f, 1.18f, 0.25f), new Vector3(0.92f, 1.18f, 0.48f), 0.09f, Steel);
            d.Beam(new Vector3(0.28f, 0.75f, -0.35f), new Vector3(0.95f, 0.75f, -0.78f), 0.09f, Steel);
            d.Cylinder(new Vector3(0.92f, 1.45f, 0.48f), 0.12f, 0.72f, 10, Vector3.up, Steel); // vent stack
            // Perimeter safety stanchions
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    d.Cylinder(new Vector3(sx * 1.48f, 0.48f, sz * 1.32f), 0.035f, 0.56f, 6, Vector3.up, Trim);
        }

        // PK 32 (b): Kilopower Unit — a small fission core buried behind a regolith berm, with its cone radiator on top.
        static void Kilopower(Draft d)
        {
            // HGW-370: Mushroom-shaped Kilopower nuclear fission tower — tall dark central pillar flaring into
            // a wide flat circular radiator canopy with warm glowing underside + metal lattice transmission frame.
            d.SquarePad(FoundationHalf(1.82f), 0.06f, 0.025f, Pit);
            d.Box(new Vector3(0f, 0.12f, 0f), new Vector3(3.1f, 0.12f, 2.8f), Steel);
            // Armored dark reactor pedestal & tall central pillar
            var core = new Vector3(-0.32f, 0f, 0f);
            d.Cylinder(core + new Vector3(0f, 0.48f, 0f), 0.56f, 0.68f, 12, Vector3.up, Pit);
            d.Cylinder(core + new Vector3(0f, 1.65f, 0f), 0.24f, 1.85f, 12, Vector3.up, Pit);
            d.Cylinder(core + new Vector3(0f, 2.48f, 0f), 0.48f, 0.26f, 12, Vector3.up, Hull);
            // Wide flat circular mushroom radiator canopy (dark top + glowing warm underside rim)
            d.Disc(core + new Vector3(0f, 2.66f, 0f), 1.48f, 0.12f, 18, Steel);
            d.Disc(core + new Vector3(0f, 2.58f, 0f), 1.38f, 0.04f, 18, Trim);
            d.Ring(2.60f, 1.36f, 1.48f, 18, Pit);
            // Metal lattice transmission frame beside tower
            var lp = new Vector3(1.18f, 0.16f, -0.55f);
            for (int c = 0; c < 4; c++)
            {
                float a = c * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                d.Beam(lp + new Vector3(Mathf.Cos(a) * 0.20f, 0f, Mathf.Sin(a) * 0.20f),
                       lp + new Vector3(Mathf.Cos(a) * 0.12f, 2.10f, Mathf.Sin(a) * 0.12f), 0.04f, Steel);
            }
            d.Box(lp + new Vector3(0f, 1.95f, 0f), new Vector3(1.05f, 0.08f, 0.12f), Steel);
            d.Cylinder(lp + new Vector3(-0.42f, 2.05f, 0f), 0.07f, 0.16f, 8, Vector3.up, Trim);
            d.Cylinder(lp + new Vector3(0.42f, 2.05f, 0f), 0.07f, 0.16f, 8, Vector3.up, Trim);
            // Power-conditioning box & coolant conduit
            d.Box(new Vector3(0.95f, 0.48f, 0.65f), new Vector3(0.88f, 0.62f, 0.85f), Hull);
            d.Beam(core + new Vector3(0.28f, 0.52f, 0.20f), new Vector3(0.55f, 0.52f, 0.65f), 0.09f, Steel);
        }

        // PK 32 (b): Colony Reactor — containment dome, turbine hall and a radiator wing.
        static void ColonyReactor(Draft d)
        {
            d.SquarePad(FoundationHalf(1.82f), 0.06f, 0.025f, Pit);
            d.Box(new Vector3(0f, 0.16f, 0f), new Vector3(3.45f, 0.18f, 3.15f), Steel);
            // Ribbed armored containment dome & collar
            d.Cylinder(new Vector3(-0.55f, 0.82f, 0f), 0.92f, 1.15f, 12, Vector3.up, Hull);
            d.Slope(1.85f, 0.22f, 1.38f, 0.92f, 12, Hull);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 0.25f;
                d.Beam(
                    new Vector3(-0.55f + Mathf.Cos(a) * 0.95f, 0.25f, Mathf.Sin(a) * 0.95f),
                    new Vector3(-0.55f + Mathf.Cos(a) * 0.24f, 1.84f, Mathf.Sin(a) * 0.24f),
                    0.065f, Steel);
            }
            // Boxy turbine & heat-exchanger hall + twin steam exhaust stacks
            d.Box(new Vector3(0.95f, 0.68f, 0.52f), new Vector3(1.10f, 0.92f, 1.25f), Hull);
            d.Box(new Vector3(0.95f, 1.12f, 0.52f), new Vector3(1.14f, 0.09f, 1.28f), Trim);
            d.Cylinder(new Vector3(0.75f, 1.58f, 0.78f), 0.14f, 0.95f, 10, Vector3.up, Steel);
            d.Cylinder(new Vector3(1.15f, 1.52f, 0.78f), 0.14f, 0.82f, 10, Vector3.up, Steel);
            // Finned vertical radiator wing bank
            for (int i = 0; i < 4; i++)
                d.Box(new Vector3(0.55f + i * 0.28f, 0.96f, -0.88f), new Vector3(0.08f, 1.48f, 1.05f), Steel);
            // Heavy external piping manifolds
            d.Beam(new Vector3(0.28f, 1.08f, 0.35f), new Vector3(0.58f, 1.08f, 0.52f), 0.11f, Steel);
            d.Beam(new Vector3(0.28f, 0.78f, -0.45f), new Vector3(0.95f, 0.78f, -0.88f), 0.10f, Steel);
            // Perimeter safety stanchions & top rail
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    d.Cylinder(new Vector3(sx * 1.60f, 0.52f, sz * 1.46f), 0.035f, 0.58f, 6, Vector3.up, Trim);
        }

        // PK 32 (b): Power Cable — a buried run with one low pole and insulators (conducts only).
        static void PowerCable(Draft d)
        {
            d.Disc(Vector3.zero, 0.55f, 0.03f, 12, Hull);
            d.Box(new Vector3(0f, 0.04f, 0f), new Vector3(3.8f, 0.06f, 0.14f), Pit);
            d.Box(new Vector3(0f, 0.04f, 0f), new Vector3(0.14f, 0.06f, 3.4f), Pit, Mathf.PI / 3f);
            d.Cylinder(new Vector3(0f, 0.8f, 0f), 0.07f, 1.6f, 8, Vector3.up, Steel);
            d.Box(new Vector3(0f, 1.55f, 0f), new Vector3(1.1f, 0.07f, 0.07f), Steel);
            d.Box(new Vector3(-0.5f, 1.47f, 0f), new Vector3(0.09f, 0.16f, 0.09f), Trim);
            d.Box(new Vector3(0.5f, 1.47f, 0f), new Vector3(0.09f, 0.16f, 0.09f), Trim);
        }

        static void Nursery(Draft d)
        {
            d.Box(new Vector3(0f, 0.05f, 0f), new Vector3(3.6f, 0.1f, 2.6f), Hull);
            d.Box(new Vector3(-0.7f, 0.4f, 0f), new Vector3(1.4f, 0.12f, 1.6f), Steel);
            d.Box(new Vector3(0.9f, 0.4f, 0f), new Vector3(1.4f, 0.12f, 1.6f), Steel);
            d.Box(new Vector3(-0.7f, 0.5f, 0f), new Vector3(1.15f, 0.1f, 1.3f), Trim);
            d.Box(new Vector3(0.9f, 0.5f, 0f), new Vector3(1.15f, 0.1f, 1.3f), Trim);
            d.Box(new Vector3(0f, 0.85f, -0.95f), new Vector3(3.0f, 0.08f, 0.5f), Steel);
            d.Box(new Vector3(-1.4f, 0.5f, -0.95f), new Vector3(0.08f, 0.7f, 0.08f), Steel);
            d.Box(new Vector3(1.4f, 0.5f, -0.95f), new Vector3(0.08f, 0.7f, 0.08f), Steel);
        }

        static void LavaTube(Draft d)
        {
            d.Box(new Vector3(0f, 0.06f, 0.4f), new Vector3(3.2f, 0.12f, 2.4f), Hull);
            d.Arch(new Vector3(0f, 0.12f, -0.2f), 1.15f, 1.6f, 10, Pit);
            d.Box(new Vector3(0f, 0.9f, 0.7f), new Vector3(1.5f, 1.5f, 0.16f), Steel);
            d.Box(new Vector3(0f, 0.55f, 0.78f), new Vector3(0.7f, 0.9f, 0.08f), Glass);
            d.Box(new Vector3(1.2f, 0.4f, 0.9f), new Vector3(0.7f, 0.55f, 0.6f), Hull);
        }

        static void HabitatDomes(Draft d)
        {
            // HGW-370: Age I Early Outpost — regolith-mounded ribbed white cylindrical habitat with yellow-trimmed
            // arched airlock door, side ISRU tanks, and an adjacent NASA Langley Mars Ice Home translucent dome.
            d.SquarePad(FoundationHalf(1.82f), 0.06f, 0.025f, Pit);

            // Ribbed white cylindrical hab module along X
            var habCenter = new Vector3(-0.22f, 0.72f, -0.45f);
            d.Cylinder(habCenter, 0.66f, 2.25f, 16, Vector3.right, Hull);
            for (int i = 0; i < 4; i++)
                d.Cylinder(new Vector3(-1.08f + i * 0.58f, 0.72f, -0.45f), 0.70f, 0.08f, 16, Vector3.right, Steel);
            // Yellow-trimmed arched airlock vestibule on +X
            d.Box(new Vector3(1.18f, 0.52f, -0.45f), new Vector3(0.56f, 0.86f, 0.84f), Hull);
            d.Box(new Vector3(1.47f, 0.54f, -0.45f), new Vector3(0.08f, 0.88f, 0.76f), Trim);
            d.Box(new Vector3(1.52f, 0.48f, -0.45f), new Vector3(0.05f, 0.68f, 0.48f), Pit);
            // Warm glowing side viewport
            d.Box(new Vector3(-0.22f, 0.76f, -1.12f), new Vector3(0.75f, 0.28f, 0.06f), Glass);
            // Side propellant/water tanks
            d.Cylinder(new Vector3(-0.78f, 0.56f, -1.32f), 0.22f, 0.92f, 12, Vector3.up, Steel);
            d.Cylinder(new Vector3(-0.26f, 0.56f, -1.32f), 0.22f, 0.92f, 12, Vector3.up, Steel);

            // Pressurized tunnel to NASA Langley Mars Ice Home (puffy translucent-ice dome with warm sunlit glow)
            d.Cylinder(new Vector3(-0.20f, 0.44f, 0.35f), 0.28f, 0.68f, 10, Vector3.forward, Steel);
            var ice = new Vector3(-0.20f, 0.10f, 1.05f);
            d.Cylinder(ice, 0.86f, 0.16f, 16, Vector3.up, Steel);
            d.Sphere(ice + new Vector3(0f, 0.48f, 0f), 0.78f, 16, 10, Glass);
            d.Ring(ice.y + 0.35f, 0.76f, 0.82f, 16, Hull);
            d.Ring(ice.y + 0.68f, 0.66f, 0.72f, 16, Hull);

            // Roof comms mast
            d.Cylinder(new Vector3(-0.22f, 1.62f, -0.45f), 0.032f, 0.58f, 6, Vector3.up, Steel);
            d.Box(new Vector3(-0.12f, 1.82f, -0.45f), new Vector3(0.24f, 0.06f, 0.14f), Trim);
        }

        static void OxygenProcessor(Draft d)
        {
            // Mars ISRU atmosphere plant on a steel skid: dust-filtered intake louvers feeding a
            // staged compressor drum, a cryo separator under the vent stack, white insulated pressure
            // vessels, a dark radiator panel, amber hazard accents and a status lamp on the stack.
            // Footprint (pad disc, 3.5 m) and overall height (2.1 m) match the old model exactly.
            // Slots: Hull gunmetal frame, Steel white insulated, Pit dark anodized, Glass lamp, Trim amber.
            const float deck = 0.22f;
            // Leveled footing pad (the placement code seats a building by its mesh bounds, so nothing goes below y = 0).
            d.SquarePad(FoundationHalf(1.75f), 0.05f, 0.025f, Hull); // Item 50: square foundation pad (was a round disc)

            // Skid: footing plates, rails, cross members and a dark deck plate.
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    d.Box(new Vector3(sx * 1.28f, 0.07f, sz * 0.78f), new Vector3(0.42f, 0.04f, 0.42f), Steel);
            d.Box(new Vector3(0f, 0.07f, 0.78f), new Vector3(0.5f, 0.04f, 0.3f), Steel);
            d.Box(new Vector3(0f, 0.07f, -0.78f), new Vector3(0.5f, 0.04f, 0.3f), Steel);
            d.Box(new Vector3(0f, 0.16f, 0.82f), new Vector3(2.9f, 0.12f, 0.12f), Hull);
            d.Box(new Vector3(0f, 0.16f, -0.82f), new Vector3(2.9f, 0.12f, 0.12f), Hull);
            for (int i = 0; i < 5; i++)
                d.Box(new Vector3(-1.38f + i * 0.69f, 0.15f, 0f), new Vector3(0.1f, 0.1f, 1.7f), Hull);
            d.Box(new Vector3(0f, deck - 0.02f, 0f), new Vector3(2.9f, 0.04f, 1.74f), Pit);
            for (int i = 0; i < 7; i++)
                d.Box(new Vector3(-1.2f + i * 0.4f, 0.12f, 0.9f), new Vector3(0.2f, 0.03f, 0.03f), Trim);

            // Intake: gunmetal housing with dark filter panels and angled louver slats on two faces.
            var hc = new Vector3(-1f, deck + 0.37f, 0.4f);
            d.Box(hc, new Vector3(0.9f, 0.74f, 0.9f), Hull);
            d.Box(new Vector3(-1f, 0.58f, 0.86f), new Vector3(0.7f, 0.55f, 0.03f), Pit);
            d.Box(new Vector3(-1.46f, 0.58f, 0.4f), new Vector3(0.03f, 0.55f, 0.7f), Pit);
            var tiltFront = Quaternion.Euler(35f, 0f, 0f);
            var tiltSide = Quaternion.Euler(0f, 0f, 35f);
            for (int i = 0; i < 6; i++)
            {
                float y = 0.34f + i * 0.095f;
                d.OrientedBox(new Vector3(-1f, y, 0.9f), new Vector3(0.72f, 0.03f, 0.15f), tiltFront, Hull);
                d.OrientedBox(new Vector3(-1.5f, y, 0.4f), new Vector3(0.15f, 0.03f, 0.72f), tiltSide, Hull);
            }
            d.Box(new Vector3(-1f, 0.27f, 0.87f), new Vector3(0.9f, 0.035f, 0.025f), Trim);

            // Staged compressor drum on top of the housing.
            d.Cylinder(new Vector3(-1f, 1.23f, 0.6f), 0.27f, 0.3f, 14, Vector3.forward, Steel);
            d.Cylinder(new Vector3(-1f, 1.23f, 0.3f), 0.22f, 0.26f, 14, Vector3.forward, Steel);
            d.Cylinder(new Vector3(-1f, 1.23f, 0.04f), 0.17f, 0.22f, 14, Vector3.forward, Steel);
            d.Cylinder(new Vector3(-1f, 1.23f, 0.45f), 0.29f, 0.04f, 14, Vector3.forward, Trim);
            d.Cylinder(new Vector3(-1f, 1.23f, 0.165f), 0.24f, 0.035f, 14, Vector3.forward, Trim);
            d.Box(new Vector3(-1f, 0.99f, 0.3f), new Vector3(0.5f, 0.06f, 0.9f), Hull);

            // Cryo separator (Sabatier / electrolysis stage) under the vent stack.
            d.Box(new Vector3(0.05f, deck + 0.3f, 0.2f), new Vector3(0.5f, 0.6f, 0.5f), Steel);
            d.Box(new Vector3(0.05f, 0.31f, 0.2f), new Vector3(0.53f, 0.05f, 0.53f), Trim);
            d.Box(new Vector3(0.05f, 0.8f, 0.2f), new Vector3(0.56f, 0.04f, 0.56f), Hull);
            d.Box(new Vector3(-0.04f, 0.6f, 0.455f), new Vector3(0.09f, 0.06f, 0.02f), Glass);
            d.Box(new Vector3(0.16f, 0.6f, 0.455f), new Vector3(0.09f, 0.06f, 0.02f), Glass);
            d.Box(new Vector3(0.06f, 0.5f, 0.455f), new Vector3(0.32f, 0.1f, 0.02f), Pit);

            // Vent stack with hazard bands, braces and the status lamp on top (top = 2.1 m).
            d.Cylinder(new Vector3(0.05f, 1.42f, 0.2f), 0.07f, 1.2f, 12, Vector3.up, Steel);
            d.Cylinder(new Vector3(0.05f, 1.3f, 0.2f), 0.09f, 0.07f, 12, Vector3.up, Trim);
            d.Cylinder(new Vector3(0.05f, 1.75f, 0.2f), 0.09f, 0.07f, 12, Vector3.up, Trim);
            d.Cylinder(new Vector3(0.05f, 2.04f, 0.2f), 0.105f, 0.05f, 12, Vector3.up, Hull);
            d.Cylinder(new Vector3(0.05f, 2.075f, 0.2f), 0.045f, 0.05f, 10, Vector3.up, Glass);
            d.Beam(new Vector3(0.05f, 1.45f, 0.2f), new Vector3(0.3f, 0.82f, 0.45f), 0.025f, Hull);
            d.Beam(new Vector3(0.05f, 1.45f, 0.2f), new Vector3(-0.2f, 0.82f, -0.05f), 0.025f, Hull);

            // Spherical cryo tank on legs, front right.
            var sc = new Vector3(0.95f, 0.94f, 0.55f);
            d.Sphere(sc, 0.42f, 18, 10, Steel);
            d.Cylinder(sc, 0.428f, 0.05f, 18, Vector3.up, Trim);
            d.Cylinder(sc + new Vector3(0f, 0.43f, 0f), 0.06f, 0.1f, 8, Vector3.up, Hull);
            d.Cylinder(sc + new Vector3(0f, 0.49f, 0f), 0.075f, 0.03f, 8, Vector3.up, Trim);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    d.Beam(sc + new Vector3(sx * 0.21f, -0.3f, sz * 0.21f), new Vector3(sc.x + sx * 0.32f, deck, sc.z + sz * 0.32f), 0.05f, Hull);

            // Horizontal pressure vessel on saddles, back right.
            var tc = new Vector3(0.45f, 0.72f, -0.62f);
            d.Cylinder(tc, 0.34f, 1.1f, 18, Vector3.right, Steel);
            d.DomeCap(tc + new Vector3(0.55f, 0f, 0f), 0.34f, Vector3.right, 18, 6, Steel);
            d.DomeCap(tc + new Vector3(-0.55f, 0f, 0f), 0.34f, Vector3.left, 18, 6, Steel);
            d.Cylinder(tc, 0.35f, 0.05f, 18, Vector3.right, Trim);
            d.Box(new Vector3(0.1f, deck + 0.1f, -0.62f), new Vector3(0.1f, 0.2f, 0.5f), Hull);
            d.Box(new Vector3(0.8f, deck + 0.1f, -0.62f), new Vector3(0.1f, 0.2f, 0.5f), Hull);

            // Radiator panel: dark anodized plate with ribs, leaned back, on struts.
            var rrot = Quaternion.Euler(-20f, 0f, 0f);
            var rc = new Vector3(-1f, 0.75f, -0.66f);
            d.OrientedBox(rc, new Vector3(0.85f, 1f, 0.04f), rrot, Pit);
            for (int i = 0; i < 7; i++)
                d.OrientedBox(rc + rrot * new Vector3(-0.375f + i * 0.125f, 0f, 0.05f), new Vector3(0.03f, 0.96f, 0.07f), rrot, Hull);
            d.OrientedBox(rc + rrot * new Vector3(0f, 0.5f, 0.05f), new Vector3(0.9f, 0.04f, 0.08f), rrot, Hull);
            d.Beam(new Vector3(-1.3f, deck, -0.95f), rc + rrot * new Vector3(-0.3f, 0.2f, -0.02f), 0.04f, Hull);
            d.Beam(new Vector3(-0.7f, deck, -0.95f), rc + rrot * new Vector3(0.3f, 0.2f, -0.02f), 0.04f, Hull);
            d.Cylinder(rc + rrot * new Vector3(0f, 0.52f, 0.06f), 0.035f, 0.88f, 8, Vector3.right, Steel);

            // Insulated process lines with amber valve collars.
            d.Cylinder(new Vector3(-1f, 1.23f, -0.31f), 0.045f, 0.55f, 8, Vector3.forward, Steel);
            d.Cylinder(new Vector3(-0.44f, 1.23f, 0.36f), 0.045f, 0.68f, 8, Vector3.right, Steel);
            d.Cylinder(new Vector3(-0.1f, 1.015f, 0.36f), 0.045f, 0.43f, 8, Vector3.up, Steel);
            d.Box(new Vector3(-0.1f, 1.23f, 0.36f), new Vector3(0.1f, 0.1f, 0.1f), Hull);
            d.Cylinder(new Vector3(-0.1f, 0.92f, 0.36f), 0.065f, 0.05f, 8, Vector3.up, Trim);
            d.Cylinder(new Vector3(0.49f, 0.62f, 0.5f), 0.04f, 0.38f, 8, Vector3.right, Steel);
            d.Cylinder(new Vector3(0.46f, 0.62f, 0.5f), 0.065f, 0.06f, 8, Vector3.right, Trim);
            d.Cylinder(new Vector3(0.15f, 0.72f, -0.165f), 0.04f, 0.23f, 8, Vector3.forward, Steel);
            d.Cylinder(new Vector3(0.15f, 0.72f, -0.12f), 0.065f, 0.05f, 8, Vector3.forward, Trim);
        }

        static void HabitatShell(Draft d, Vector3 origin, float radius, float skirt, int slices, int stacks, bool door, float doorYaw)
        {
            d.Cylinder(origin + new Vector3(0f, skirt * 0.5f, 0f), radius * 0.96f, skirt, slices, Vector3.up, Steel);
            d.Hemisphere(origin + new Vector3(0f, skirt, 0f), radius, slices, Mathf.Max(stacks, 12), Hull);
            d.Cylinder(origin + new Vector3(0f, skirt, 0f), radius + 0.06f, 0.1f, slices, Vector3.up, Trim);

            int windows = door ? 4 : 6;
            for (int i = 0; i < windows; i++)
            {
                float a = (Mathf.PI * 2f * i) / windows + 0.55f;
                float blocked = door ? doorYaw : 0f;
                if (Facing(a, blocked, door ? 50f : 38f))
                    continue;
                if (door && Facing(a, doorYaw + Mathf.PI, 46f))
                    continue;
                const float phi = 1.05f;
                var normal = new Vector3(Mathf.Cos(a) * Mathf.Cos(phi), Mathf.Sin(phi), Mathf.Sin(a) * Mathf.Cos(phi));
                var center = origin + new Vector3(0f, skirt, 0f) + normal * (radius + 0.02f);
                float size = radius * (door ? 0.28f : 0.32f);
                // Thin axis of the box is local Z. Yaw turns that axis onto the window's outward direction.
                float yaw = Mathf.Atan2(normal.x, normal.z);
                d.Box(center, new Vector3(size, size * 0.72f, 0.06f), Glass, yaw);
            }

            if (!door) return;
            var outDir = new Vector3(Mathf.Cos(doorYaw), 0f, Mathf.Sin(doorYaw));
            var doorCenter = origin + outDir * (radius * 0.9f) + new Vector3(0f, skirt * 0.72f, 0f);
            float doorYawBox = Mathf.Atan2(outDir.x, outDir.z);
            d.Box(doorCenter, new Vector3(radius * 0.72f, skirt * 1.35f, 0.08f), Steel, doorYawBox);
            d.Box(doorCenter + outDir * 0.04f + new Vector3(0f, -0.02f, 0f), new Vector3(radius * 0.4f, skirt * 1.05f, 0.05f), Pit, doorYawBox);
            d.Box(origin + outDir * (radius + radius * 0.28f) + new Vector3(0f, 0.05f, 0f), new Vector3(radius * 0.7f, 0.06f, radius * 0.5f), Hull, doorYawBox);
        }

        static bool Facing(float angle, float target, float degrees)
        {
            return Mathf.Abs(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, target * Mathf.Rad2Deg)) < degrees;
        }

        static void Dome(Draft d, float radius, bool airlock)
        {
            d.SquarePad(FoundationHalf(radius + 0.45f), 0.06f, 0.025f, Pit);
            // Heavy bolted foundation ring collar
            d.Cylinder(new Vector3(0f, 0.14f, 0f), radius + 0.12f, 0.24f, 16, Vector3.up, Steel);
            d.Ring(0.26f, radius - 0.04f, radius + 0.15f, 16, Hull);
            // Translucent matte-tinted pressurized dome panels
            d.Hemisphere(new Vector3(0f, 0.24f, 0f), radius, 16, 8, Glass);

            // Visible triangulated geodesic lattice strut framework around the dome exterior
            const int meridians = 12;
            const int rings = 3;
            float rFrame = radius + 0.035f;
            float[] ringAngles = { 0.0f, 0.48f, 0.96f, 1.38f };
            for (int r = 0; r < rings; r++)
            {
                float phi0 = ringAngles[r];
                float phi1 = ringAngles[r + 1];
                float rad0 = Mathf.Cos(phi0) * rFrame;
                float y0 = 0.24f + Mathf.Sin(phi0) * rFrame;
                float rad1 = Mathf.Cos(phi1) * rFrame;
                float y1 = 0.24f + Mathf.Sin(phi1) * rFrame;
                for (int m = 0; m < meridians; m++)
                {
                    float a0 = m * (Mathf.PI * 2f / meridians);
                    float a1 = ((m + 1) % meridians) * (Mathf.PI * 2f / meridians);
                    Vector3 p00 = new Vector3(Mathf.Cos(a0) * rad0, y0, Mathf.Sin(a0) * rad0);
                    Vector3 p10 = new Vector3(Mathf.Cos(a1) * rad0, y0, Mathf.Sin(a1) * rad0);
                    Vector3 p01 = new Vector3(Mathf.Cos(a0) * rad1, y1, Mathf.Sin(a0) * rad1);
                    Vector3 p11 = new Vector3(Mathf.Cos(a1) * rad1, y1, Mathf.Sin(a1) * rad1);
                    d.Beam(p00, p01, 0.042f, Steel);  // meridian rib
                    d.Beam(p01, p11, 0.038f, Steel);  // horizontal ring girder
                    d.Beam(p00, p11, 0.026f, Steel);  // geodesic diagonal strut
                }
            }
            // Crown hub ring
            d.Cylinder(new Vector3(0f, 0.24f + rFrame * 0.98f, 0f), rFrame * 0.22f, 0.08f, 12, Vector3.up, Steel);

            // Interior crop/planter beds visible beneath the dome
            d.Box(new Vector3(-radius * 0.35f, 0.30f, 0f), new Vector3(radius * 0.42f, 0.14f, radius * 0.95f), Trim);
            d.Box(new Vector3(radius * 0.35f, 0.30f, 0f), new Vector3(radius * 0.42f, 0.14f, radius * 0.95f), Trim);

            // Airlock vestibule + side HVAC unit
            d.Box(new Vector3(0f, 0.48f, radius * 0.88f), new Vector3(0.76f, 0.78f, 0.62f), Hull);
            d.Box(new Vector3(0f, 0.86f, radius * 0.88f), new Vector3(0.80f, 0.07f, 0.66f), Trim);
            d.Box(new Vector3(0f, 0.44f, radius * 0.88f + 0.32f), new Vector3(0.46f, 0.62f, 0.05f), Pit);
            if (!airlock)
                d.Cylinder(new Vector3(radius * 0.92f, 0.52f, -0.35f), 0.22f, 0.68f, 10, Vector3.up, Steel);
        }

        static void Windmill(Draft d)
        {
            d.Box(new Vector3(0f, 0.07f, 0f), new Vector3(2.9f, 0.12f, 2.5f), Hull);
            d.Box(new Vector3(0.45f, 0.22f, 0.35f), new Vector3(1.5f, 0.22f, 1.0f), Trim);
            d.Cylinder(new Vector3(0f, 1.05f, 0f), 0.14f, 2.05f, 12, Vector3.up, Steel);
            d.Box(new Vector3(0f, 2.2f, 0f), new Vector3(0.42f, 0.32f, 0.5f), Steel);
            d.Cylinder(new Vector3(0f, 2.45f, 0f), 0.2f, 0.28f, 12, Vector3.forward, Trim);
            d.Box(new Vector3(0.75f, 0.18f, -0.85f), new Vector3(0.55f, 0.35f, 0.4f), Hull);
        }

        static void Geothermal(Draft d)
        {
            d.Box(new Vector3(0f, 0.06f, 0f), new Vector3(3.6f, 0.12f, 2.4f), Hull);
            d.Box(new Vector3(-0.35f, 0.55f, 0f), new Vector3(2.0f, 0.9f, 1.4f), Steel);
            d.Cylinder(new Vector3(1.15f, 0.7f, 0f), 0.55f, 0.35f, 14, Vector3.right, Steel);
            d.Box(new Vector3(1.38f, 0.7f, 0.7f), new Vector3(0.08f, 0.9f, 0.16f), Trim);
            d.Box(new Vector3(1.38f, 1.15f, 0f), new Vector3(0.08f, 0.16f, 0.9f), Trim);
            d.Box(new Vector3(1.38f, 0.7f, -0.7f), new Vector3(0.08f, 0.9f, 0.16f), Trim);
            d.Cylinder(new Vector3(-1.15f, 0.85f, 0.55f), 0.1f, 0.8f, 6, Vector3.up, Trim);
        }

        static void Algae(Draft d)
        {
            d.Disc(new Vector3(-0.85f, 0.08f, 0.15f), 0.75f, 0f, 14, Glass);
            d.Disc(new Vector3(0.55f, 0.08f, -0.45f), 0.65f, 0f, 14, Glass);
            d.Disc(new Vector3(0.7f, 0.08f, 0.7f), 0.5f, 0f, 12, Glass);
            d.Ring(0.1f, 0.62f, 0.78f, 14, Steel);
            d.Box(new Vector3(-0.2f, 0.4f, -1.15f), new Vector3(1.3f, 0.55f, 0.7f), Hull);
            d.Beam(new Vector3(-0.2f, 0.55f, -0.75f), new Vector3(0.7f, 0.35f, 0.55f), 0.06f, Trim);
        }

        static void Biosphere(Draft d)
        {
            d.Box(new Vector3(0f, 0.05f, 0f), new Vector3(4.0f, 0.1f, 3.0f), Hull);
            d.Box(new Vector3(0f, 0.55f, 0f), new Vector3(1.6f, 0.9f, 1.3f), Steel);
            d.Box(new Vector3(0f, 0.55f, 0.68f), new Vector3(0.8f, 0.4f, 0.06f), Glass);
            d.Hemisphere(new Vector3(-1.25f, 0.1f, 0.15f), 0.75f, 12, 6, Glass);
            d.Hemisphere(new Vector3(1.25f, 0.1f, -0.2f), 0.6f, 12, 6, Glass);
            d.Box(new Vector3(-0.55f, 0.25f, 0.1f), new Vector3(0.7f, 0.3f, 0.35f), Hull);
            d.Box(new Vector3(0.7f, 0.25f, -0.05f), new Vector3(0.55f, 0.28f, 0.35f), Hull);
        }

        sealed class Draft
        {
            readonly List<Vector3> verts = new();
            readonly List<Vector3> normals = new();
            readonly List<int>[] tris = { new(), new(), new(), new(), new() };

            public void Box(Vector3 center, Vector3 size, int sub, float yaw = 0f)
            {
                int start = verts.Count;
                Vector3 h = size * 0.5f;
                Vector3[] faces = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
                foreach (var n in faces)
                {
                    Vector3 tangent = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up;
                    Vector3 bitangent = Vector3.Cross(n, tangent).normalized;
                    tangent = Vector3.Cross(bitangent, n).normalized;
                    Vector3 faceCenter = center + Vector3.Scale(n, h);
                    Vector3 tu = Vector3.Scale(tangent, h);
                    Vector3 tv = Vector3.Scale(bitangent, h);
                    int i = verts.Count;
                    verts.Add(faceCenter - tu - tv);
                    verts.Add(faceCenter + tu - tv);
                    verts.Add(faceCenter + tu + tv);
                    verts.Add(faceCenter - tu + tv);
                    for (int k = 0; k < 4; k++) normals.Add(n);
                    tris[sub].Add(i); tris[sub].Add(i + 2); tris[sub].Add(i + 1);
                    tris[sub].Add(i); tris[sub].Add(i + 3); tris[sub].Add(i + 2);
                }
                if (Mathf.Abs(yaw) < 0.001f) return;
                var rot = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
                for (int i = start; i < verts.Count; i++)
                {
                    verts[i] = center + rot * (verts[i] - center);
                    normals[i] = rot * normals[i];
                }
            }

            public void Cylinder(Vector3 center, float radius, float height, int segments, Vector3 axis, int sub)
            {
                axis.Normalize();
                Quaternion align = Quaternion.FromToRotation(Vector3.up, axis);
                float half = height * 0.5f;
                int ring = verts.Count;
                for (int i = 0; i < segments; i++)
                {
                    float a = (Mathf.PI * 2f * i) / segments;
                    Vector3 radial = align * new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                    verts.Add(center + axis * half + radial);
                    verts.Add(center - axis * half + radial);
                    normals.Add(radial.normalized);
                    normals.Add(radial.normalized);
                }
                for (int i = 0; i < segments; i++)
                {
                    int i0 = ring + i * 2;
                    int i1 = ring + ((i + 1) % segments) * 2;
                    tris[sub].Add(i0); tris[sub].Add(i1); tris[sub].Add(i0 + 1);
                    tris[sub].Add(i1); tris[sub].Add(i1 + 1); tris[sub].Add(i0 + 1);
                }
                Cap(center + axis * half, axis, radius, segments, align, sub);
                Cap(center - axis * half, -axis, radius, segments, align, sub);
            }

            public void Beam(Vector3 a, Vector3 b, float thickness, int sub)
            {
                Vector3 dir = b - a;
                float len = dir.magnitude;
                if (len < 0.001f) return;
                int start = verts.Count;
                Box((a + b) * 0.5f, new Vector3(thickness, len, thickness), sub);
                Quaternion rot = Quaternion.FromToRotation(Vector3.up, dir / len);
                Vector3 mid = (a + b) * 0.5f;
                for (int i = start; i < verts.Count; i++)
                {
                    verts[i] = mid + rot * (verts[i] - mid);
                    normals[i] = rot * normals[i];
                }
            }

            public void OrientedBox(Vector3 center, Vector3 size, Quaternion rot, int sub)
            {
                int start = verts.Count;
                Box(center, size, sub);
                for (int i = start; i < verts.Count; i++)
                {
                    verts[i] = center + rot * (verts[i] - center);
                    normals[i] = rot * normals[i];
                }
            }

            public void Sphere(Vector3 center, float radius, int slices, int stacks, int sub)
            {
                int start = verts.Count;
                for (int y = 0; y <= stacks; y++)
                {
                    float phi = ((y / (float)stacks) - 0.5f) * Mathf.PI;
                    float rr = Mathf.Cos(phi) * radius;
                    float yy = Mathf.Sin(phi) * radius;
                    for (int x = 0; x <= slices; x++)
                    {
                        float theta = (x / (float)slices) * Mathf.PI * 2f;
                        Vector3 p = center + new Vector3(Mathf.Cos(theta) * rr, yy, Mathf.Sin(theta) * rr);
                        verts.Add(p);
                        normals.Add((p - center).normalized);
                    }
                }
                int stride = slices + 1;
                for (int y = 0; y < stacks; y++)
                for (int x = 0; x < slices; x++)
                {
                    int i = start + y * stride + x;
                    tris[sub].Add(i); tris[sub].Add(i + stride); tris[sub].Add(i + 1);
                    tris[sub].Add(i + 1); tris[sub].Add(i + stride); tris[sub].Add(i + stride + 1);
                }
            }

            /// <summary>Hemispherical end cap whose pole points along <paramref name="dir"/>.</summary>
            public void DomeCap(Vector3 center, float radius, Vector3 dir, int slices, int stacks, int sub)
            {
                int start = verts.Count;
                Hemisphere(center, radius, slices, stacks, sub);
                Quaternion rot = Quaternion.FromToRotation(Vector3.up, dir.normalized);
                for (int i = start; i < verts.Count; i++)
                {
                    verts[i] = center + rot * (verts[i] - center);
                    normals[i] = rot * normals[i];
                }
            }

            /// <summary>
            /// Item 50: crisp axis-aligned square foundation slab with a small chamfered (beveled) top edge.
            /// The bottom sits on y = 0, so seating a building by its lowest renderer is unchanged.
            /// </summary>
            public void SquarePad(float half, float top, float bevel, int sub)
            {
                bevel = Mathf.Clamp(bevel, 0.005f, Mathf.Min(half * 0.5f, top * 0.8f));
                float shoulder = top - bevel;
                float inner = half - bevel;
                // Straight sides from the ground up to the bevel shoulder.
                Box(new Vector3(0f, shoulder * 0.5f, 0f), new Vector3(half * 2f, shoulder, half * 2f), sub);
                Vector3[] outer = { new(-half, shoulder, -half), new(half, shoulder, -half), new(half, shoulder, half), new(-half, shoulder, half) };
                Vector3[] edge = { new(-inner, top, -inner), new(inner, top, -inner), new(inner, top, inner), new(-inner, top, inner) };
                // Chamfer: four sloped strips from the outer shoulder up to the inner top edge.
                for (int e = 0; e < 4; e++)
                {
                    int e2 = (e + 1) % 4;
                    Vector3 side = (outer[e] + outer[e2]) * 0.5f;
                    side.y = 0f;
                    Vector3 n = (side.normalized + Vector3.up).normalized;
                    int i = verts.Count;
                    verts.Add(outer[e]); verts.Add(outer[e2]); verts.Add(edge[e2]); verts.Add(edge[e]);
                    for (int k = 0; k < 4; k++) normals.Add(n);
                    tris[sub].Add(i); tris[sub].Add(i + 2); tris[sub].Add(i + 1);
                    tris[sub].Add(i); tris[sub].Add(i + 3); tris[sub].Add(i + 2);
                }
                // Flat top.
                int t0 = verts.Count;
                for (int k = 0; k < 4; k++) { verts.Add(edge[k]); normals.Add(Vector3.up); }
                tris[sub].Add(t0); tris[sub].Add(t0 + 2); tris[sub].Add(t0 + 1);
                tris[sub].Add(t0); tris[sub].Add(t0 + 3); tris[sub].Add(t0 + 2);
            }

            public void Disc(Vector3 center, float radius, float y, int segments, int sub)
            {
                Cap(center + Vector3.up * y, Vector3.up, radius, segments, Quaternion.identity, sub);
            }

            public void Ring(float y, float inner, float outer, int segments, int sub)
            {
                int ring = verts.Count;
                for (int i = 0; i < segments; i++)
                {
                    float a = (Mathf.PI * 2f * i) / segments;
                    float c = Mathf.Cos(a);
                    float s = Mathf.Sin(a);
                    verts.Add(new Vector3(c * outer, y, s * outer));
                    verts.Add(new Vector3(c * inner, y, s * inner));
                    normals.Add(Vector3.up);
                    normals.Add(Vector3.up);
                }
                for (int i = 0; i < segments; i++)
                {
                    int i0 = ring + i * 2;
                    int i1 = ring + ((i + 1) % segments) * 2;
                    tris[sub].Add(i0); tris[sub].Add(i0 + 1); tris[sub].Add(i1);
                    tris[sub].Add(i1); tris[sub].Add(i0 + 1); tris[sub].Add(i1 + 1);
                }
            }

            public void Slope(float yTop, float rTop, float yBottom, float rBottom, int segments, int sub)
            {
                int ring = verts.Count;
                for (int i = 0; i < segments; i++)
                {
                    float a = (Mathf.PI * 2f * i) / segments;
                    float c = Mathf.Cos(a);
                    float s = Mathf.Sin(a);
                    Vector3 top = new Vector3(c * rTop, yTop, s * rTop);
                    Vector3 bot = new Vector3(c * rBottom, yBottom, s * rBottom);
                    Vector3 tangent = new Vector3(-s, 0f, c);
                    Vector3 n = Vector3.Cross(tangent, bot - top).normalized;
                    if (n.y < 0f) n = -n;
                    verts.Add(top);
                    verts.Add(bot);
                    normals.Add(n);
                    normals.Add(n);
                }
                for (int i = 0; i < segments; i++)
                {
                    int i0 = ring + i * 2;
                    int i1 = ring + ((i + 1) % segments) * 2;
                    tris[sub].Add(i0); tris[sub].Add(i0 + 1); tris[sub].Add(i1);
                    tris[sub].Add(i1); tris[sub].Add(i0 + 1); tris[sub].Add(i1 + 1);
                }
            }

            public void Hemisphere(Vector3 center, float radius, int slices, int stacks, int sub)
            {
                int start = verts.Count;
                int cols = slices;
                for (int y = 0; y <= stacks; y++)
                {
                    float phi = (y / (float)stacks) * Mathf.PI * 0.5f;
                    float rr = Mathf.Cos(phi) * radius;
                    float yy = Mathf.Sin(phi) * radius;
                    for (int x = 0; x <= cols; x++)
                    {
                        float theta = (x / (float)cols) * Mathf.PI * 2f;
                        Vector3 p = center + new Vector3(Mathf.Cos(theta) * rr, yy, Mathf.Sin(theta) * rr);
                        verts.Add(p);
                        normals.Add((p - center).normalized);
                    }
                }
                int stride = cols + 1;
                for (int y = 0; y < stacks; y++)
                for (int x = 0; x < cols; x++)
                {
                    int i = start + y * stride + x;
                    tris[sub].Add(i);
                    tris[sub].Add(i + stride);
                    tris[sub].Add(i + 1);
                    tris[sub].Add(i + 1);
                    tris[sub].Add(i + stride);
                    tris[sub].Add(i + stride + 1);
                }
            }

            public void Arch(Vector3 center, float radius, float length, int segments, int sub)
            {
                int ring = verts.Count;
                float half = length * 0.5f;
                for (int i = 0; i <= segments; i++)
                {
                    float a = Mathf.PI * i / segments;
                    float c = Mathf.Cos(a);
                    float s = Mathf.Sin(a);
                    Vector3 radial = new Vector3(c * radius, s * radius, 0f);
                    Vector3 n = new Vector3(c, s, 0f);
                    verts.Add(center + radial + new Vector3(0f, 0f, half));
                    verts.Add(center + radial + new Vector3(0f, 0f, -half));
                    normals.Add(n);
                    normals.Add(n);
                }
                for (int i = 0; i < segments; i++)
                {
                    int i0 = ring + i * 2;
                    int i1 = ring + (i + 1) * 2;
                    tris[sub].Add(i0); tris[sub].Add(i1); tris[sub].Add(i0 + 1);
                    tris[sub].Add(i1); tris[sub].Add(i1 + 1); tris[sub].Add(i0 + 1);
                }
            }

            void Cap(Vector3 center, Vector3 normal, float radius, int segments, Quaternion align, int sub)
            {
                int hub = verts.Count;
                verts.Add(center);
                normals.Add(normal);
                int rim = verts.Count;
                for (int i = 0; i < segments; i++)
                {
                    float a = (Mathf.PI * 2f * i) / segments;
                    verts.Add(center + align * new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
                    normals.Add(normal);
                }
                bool flip = Vector3.Dot(normal, align * Vector3.up) < 0f;
                for (int i = 0; i < segments; i++)
                {
                    int a = rim + i;
                    int b = rim + (i + 1) % segments;
                    if (flip) { tris[sub].Add(hub); tris[sub].Add(a); tris[sub].Add(b); }
                    else { tris[sub].Add(hub); tris[sub].Add(b); tris[sub].Add(a); }
                }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(verts);
                mesh.SetNormals(normals);

                // HGW-346: Height-mapped box UVs (U wraps horizontally along walls, V = height/2.2m clamped [0,1])
                // so native HDRP/Lit textures render both crisp panel seams and heavy bottom-up Martian dust.
                var uvs = new Vector2[verts.Count];
                for (int i = 0; i < verts.Count; i++)
                {
                    Vector3 p = verts[i];
                    Vector3 n = i < normals.Count ? normals[i] : Vector3.up;
                    float ax = Mathf.Abs(n.x);
                    float ay = Mathf.Abs(n.y);
                    float az = Mathf.Abs(n.z);
                    float u = ay > 0.65f ? (p.x + p.z) * 0.45f : (ax > az ? p.z * 0.55f : p.x * 0.55f);
                    float v = Mathf.Clamp01(p.y / 2.2f);
                    uvs[i] = new Vector2(u, v);
                }
                mesh.SetUVs(0, uvs);

                int count = 0;
                for (int i = 0; i < tris.Length; i++)
                    if (tris[i].Count > 0) count = i + 1;
                mesh.subMeshCount = Mathf.Max(1, count);
                for (int i = 0; i < mesh.subMeshCount; i++)
                    mesh.SetTriangles(tris[i], i);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                return mesh;
            }
        }
    }
}
