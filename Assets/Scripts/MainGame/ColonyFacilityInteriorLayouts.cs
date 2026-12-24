using GameDevTV.RTS.Units;
using UnityEngine;
using M = GameDevTV.RTS.MainGame.InteriorMats;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Solar Greenhouse (also used for Bio-Dome / Greenery Dome / Lichen Nursery / Biosphere Center).
    /// Pressurized hydroponics bay: 4 tiered grow-bed racks packed with multi-tone crops, full-spectrum LED grow-light bars,
    /// stainless nutrient reservoir tanks &amp; irrigation manifold pipes, climate telemetry console, and seed/harvest crates.
    /// </summary>
    public sealed class GreenhouseInteriorLayout : EnclosedRectInteriorBase
    {
        public override string BuildingName => "Solar Greenhouse";
        public override string Hint => "Hydroponics bay: tiered Martian crop racks, grow lamps, nutrient tanks and climate console.";
        protected override float HX => 4.6f;
        protected override float HZ => 3.3f;
        protected override float Ceil => 3.5f;
        protected override int FloorMat => M.Tile;
        protected override Color LightColor => new Color(1.0f, 0.90f, 0.80f);
        protected override float LightIntensity => 2.1f;

        static readonly InteriorSpot[] RoomSpots =
        {
            new InteriorSpot(SeatPose.Sit,  "Climate desk", new Vector3(-2.65f, 0.08f, -1.60f), 0.50f, Vector3.left, 0f, -0.45f, -1.15f),
            new InteriorSpot(SeatPose.None, "West crops",   new Vector3(-1.35f, 0.08f,  0.60f), 0f, Vector3.left),
            new InteriorSpot(SeatPose.None, "East crops",   new Vector3( 1.35f, 0.08f,  0.60f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "Center aisle", new Vector3( 0.00f, 0.08f, -0.30f), 0f, Vector3.forward),
            new InteriorSpot(SeatPose.None, "Nutrient bay", new Vector3( 2.35f, 0.08f,  1.85f), 0f, Vector3.forward),
            new InteriorSpot(SeatPose.None, "Harvest rack", new Vector3( 2.25f, 0.08f, -1.75f), 0f, Vector3.right),
        };
        protected override InteriorSpot[] Spots => RoomSpots;

        protected override void BuildProps(InteriorMeshBuilder b)
        {
            // Four 2-tier hydroponic grow-bed racks flanking the center walkway.
            float[] rackX = { -2.95f, -1.95f, 1.95f, 2.95f };
            for (int r = 0; r < rackX.Length; r++)
            {
                float x = rackX[r];
                float z0 = -0.75f, z1 = 1.95f, zc = (z0 + z1) * 0.5f, len = z1 - z0;
                // Upright frame posts.
                foreach (float pz in new[] { z0 + 0.08f, zc, z1 - 0.08f })
                {
                    b.Box(M.Steel, new Vector3(x - 0.34f, FY + 1.15f, pz), new Vector3(0.05f, 2.30f, 0.05f));
                    b.Box(M.Steel, new Vector3(x + 0.34f, FY + 1.15f, pz), new Vector3(0.05f, 2.30f, 0.05f));
                }
                // Two grow troughs + soil + leafy crop rows + overhead pink-amber LED grow bars.
                foreach (float ty in new[] { 0.65f, 1.52f })
                {
                    b.Box(M.White, new Vector3(x, FY + ty, zc), new Vector3(0.70f, 0.16f, len));
                    b.Box(M.Soil,  new Vector3(x, FY + ty + 0.085f, zc), new Vector3(0.60f, 0.04f, len - 0.10f));
                    // Lush multi-tone crop clusters.
                    for (int k = 0; k < 6; k++)
                    {
                        float cz = z0 + 0.28f + k * 0.43f;
                        int lm = (k + r) % 3 == 0 ? M.Leaf2 : (k % 2 == 0 ? M.Leaf : M.Plant);
                        b.Blob(lm, new Vector3(x - 0.14f, FY + ty + 0.25f, cz), new Vector3(0.16f, 0.15f, 0.17f), 7, 4);
                        b.Blob((k + r) % 2 == 0 ? M.Plant : M.Leaf2, new Vector3(x + 0.14f, FY + ty + 0.24f, cz + 0.05f), new Vector3(0.15f, 0.14f, 0.16f), 7, 4);
                    }
                    // Full-spectrum LED grow-light bar above each tier.
                    float ly = ty + 0.70f;
                    b.Box(M.DarkSteel, new Vector3(x, FY + ly + 0.03f, zc), new Vector3(0.28f, 0.04f, len - 0.12f));
                    b.Box(M.Grow,      new Vector3(x, FY + ly, zc), new Vector3(0.18f, 0.02f, len - 0.18f));
                }
            }

            // Twin stainless nutrient-solution reservoir tanks on the far-right corner + overhead irrigation pipe.
            AddVerticalTank(b, new Vector3(3.65f, FY, 2.35f), 0.42f, 2.15f, M.Steel, M.Navy, M.CyanGlow);
            AddVerticalTank(b, new Vector3(2.65f, FY, 2.48f), 0.36f, 1.95f, M.White, M.Green, M.Green);
            b.Beam(M.Steel, new Vector3(3.65f, FY + 2.25f, 2.35f), new Vector3(-2.95f, FY + 2.35f, 1.95f), 0.07f);
            b.Beam(M.Steel, new Vector3(2.65f, FY + 2.05f, 2.48f), new Vector3( 2.95f, FY + 2.35f, 1.95f), 0.06f);

            // Climate & humidity control console + stool on the near-left.
            AddConsole(b, new Vector3(-3.55f, FY, -1.60f), 90f, 1.35f, M.Screen);
            AddStool(b, new Vector3(-2.65f, FY, -1.60f), M.Cushion);

            // Seed & harvest crate shelving on the near-right.
            AddShelfUnit(b, new Vector3(3.65f, FY, -1.75f), -90f, 1.35f, 1.95f, 0.50f, M.Leaf);
        }
    }

    /// <summary>
    /// Science Lab: cleanroom Martian research facility with central sample-analysis island, sealed bio/geology glovebox hood,
    /// dual research workstations with stools, cryo-sample storage cabinet, and telemetry server rack.
    /// </summary>
    public sealed class ScienceLabInteriorLayout : EnclosedRectInteriorBase
    {
        public override string BuildingName => "Science Lab";
        public override string Hint => "Cleanroom research lab: analysis island, sealed glovebox, cryo-storage and telemetry workstations.";
        protected override float HX => 4.4f;
        protected override float HZ => 3.1f;
        protected override float Ceil => 3.3f;
        protected override int WallMat => M.White;
        protected override int FloorMat => M.Tile;
        protected override Color LightColor => new Color(0.92f, 0.97f, 1.0f);
        protected override float LightIntensity => 2.15f;

        static readonly InteriorSpot[] RoomSpots =
        {
            new InteriorSpot(SeatPose.Sit,  "Research terminal A", new Vector3(-2.55f, 0.08f,  0.90f), 0.50f, Vector3.left,  0f, -0.45f, -1.15f),
            new InteriorSpot(SeatPose.Sit,  "Research terminal B", new Vector3(-2.55f, 0.08f, -0.90f), 0.50f, Vector3.left,  0f, -0.45f, -1.15f),
            new InteriorSpot(SeatPose.None, "Analysis island W",   new Vector3(-0.95f, 0.08f, -0.10f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "Analysis island E",   new Vector3( 1.05f, 0.08f, -0.10f), 0f, Vector3.left),
            new InteriorSpot(SeatPose.None, "Glovebox hood",       new Vector3( 2.55f, 0.08f,  0.65f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "Server rack",         new Vector3( 2.55f, 0.08f, -1.35f), 0f, Vector3.right),
        };
        protected override InteriorSpot[] Spots => RoomSpots;

        protected override void BuildProps(InteriorMeshBuilder b)
        {
            // Central stainless sample-analysis island with microscopes, spectrometer & glowing specimen vials.
            b.Box(M.DarkSteel, new Vector3(0.05f, FY + 0.42f, -0.15f), new Vector3(1.15f, 0.84f, 2.35f));
            b.Box(M.White,     new Vector3(0.05f, FY + 0.87f, -0.15f), new Vector3(1.26f, 0.06f, 2.48f));
            // Spectrometer housing + regolith core sample tray.
            b.Box(M.Steel,     new Vector3(0.05f, FY + 1.08f,  0.55f), new Vector3(0.62f, 0.36f, 0.52f));
            b.Box(M.CyanGlow,  new Vector3(0.05f, FY + 1.14f,  0.28f), new Vector3(0.38f, 0.14f, 0.03f));
            b.Box(M.DarkSteel, new Vector3(0.05f, FY + 0.94f, -0.15f), new Vector3(0.56f, 0.08f, 0.48f));
            b.Box(M.Regolith,  new Vector3(0.05f, FY + 0.99f, -0.15f), new Vector3(0.46f, 0.06f, 0.38f));
            // Specimen stasis vials in a glowing rack.
            b.Box(M.DarkSteel, new Vector3(0.05f, FY + 0.95f, -0.82f), new Vector3(0.48f, 0.10f, 0.22f));
            for (int v = -2; v <= 2; v++)
                b.Cyl(v % 2 == 0 ? M.CyanGlow : M.Green, new Vector3(0.05f + v * 0.09f, FY + 1.00f, -0.82f), 0.028f, 0f, 0.22f, 0f, 360f, 8, true);

            // Left (-x) wall: Dual research computer workstations + lab stools.
            AddConsole(b, new Vector3(-3.45f, FY,  0.90f), 90f, 1.45f, M.CyanGlow);
            AddStool(b,   new Vector3(-2.55f, FY,  0.90f), M.Navy);
            AddConsole(b, new Vector3(-3.45f, FY, -0.90f), 90f, 1.45f, M.Screen);
            AddStool(b,   new Vector3(-2.55f, FY, -0.90f), M.Navy);

            // Right (+x) wall: Sealed bio/geology glovebox containment hood with glass front and interior work lamp.
            b.Box(M.DarkSteel, new Vector3(3.48f, FY + 0.44f, 0.65f), new Vector3(0.86f, 0.88f, 1.95f));
            b.Box(M.White,     new Vector3(3.48f, FY + 1.42f, 0.65f), new Vector3(0.82f, 1.08f, 1.88f));
            b.Box(M.Glass,     new Vector3(3.06f, FY + 1.40f, 0.65f), new Vector3(0.04f, 0.72f, 1.56f));
            b.Box(M.Strip,     new Vector3(3.42f, FY + 1.88f, 0.65f), new Vector3(0.18f, 0.03f, 1.45f));
            b.Box(M.Green,     new Vector3(3.05f, FY + 1.84f, 1.38f), new Vector3(0.04f, 0.06f, 0.14f));
            // Glove ports on the glass front.
            b.Cyl(M.DarkSteel, new Vector3(3.04f, FY + 1.18f, 0.35f), 0.10f, -0.02f, 0.02f, 0f, 360f, 10, true);
            b.Cyl(M.DarkSteel, new Vector3(3.04f, FY + 1.18f, 0.95f), 0.10f, -0.02f, 0.02f, 0f, 360f, 10, true);

            // Cryo-sample storage unit & telemetry server rack on the near-right.
            AddVerticalTank(b, new Vector3(3.55f, FY, -0.68f), 0.36f, 1.85f, M.White, M.CyanGlow, M.CyanGlow);
            AddServerRack(b,   new Vector3(3.58f, FY, -1.55f), -90f, 0.82f, 2.08f, 0.58f);
        }
    }

    /// <summary>
    /// Water Ice Aquifer (also Subglacial Water Extractor): industrial borehole wellhead, twin tall stainless meltwater
    /// filtration tanks with cyan sight-gauges, thermal heat-exchanger skid, overhead hoist gantry, and pump console.
    /// </summary>
    public sealed class AquiferInteriorLayout : EnclosedRectInteriorBase
    {
        public override string BuildingName => "Water Ice Aquifer";
        public override string Hint => "Subsurface meltwater station: borehole wellhead, filtration tanks, heat exchanger and pump controls.";
        protected override float HX => 4.5f;
        protected override float HZ => 3.2f;
        protected override float Ceil => 3.6f;
        protected override Color LightColor => new Color(0.88f, 0.96f, 1.0f);

        static readonly InteriorSpot[] RoomSpots =
        {
            new InteriorSpot(SeatPose.Sit,  "Pump console",   new Vector3(-2.65f, 0.08f, -1.20f), 0.50f, Vector3.left, 0f, -0.45f, -1.15f),
            new InteriorSpot(SeatPose.None, "Wellhead W",     new Vector3(-1.35f, 0.08f,  0.35f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "Wellhead E",     new Vector3( 1.25f, 0.08f,  0.35f), 0f, Vector3.left),
            new InteriorSpot(SeatPose.None, "Filter tanks",   new Vector3( 2.05f, 0.08f, -1.05f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "Heat exchanger", new Vector3(-2.15f, 0.08f,  1.50f), 0f, Vector3.left),
            new InteriorSpot(SeatPose.None, "Deck inspection",new Vector3( 0.00f, 0.08f, -1.75f), 0f, Vector3.forward),
        };
        protected override InteriorSpot[] Spots => RoomSpots;

        protected override void BuildProps(InteriorMeshBuilder b)
        {
            // Central reinforced subsurface borehole wellhead collar & vertical drill casing.
            Vector3 well = new Vector3(-0.10f, FY, 0.35f);
            AddHazardStrip(b, well.x, well.z - 0.98f, 1.9f, 0.24f, 8);
            AddHazardStrip(b, well.x, well.z + 0.98f, 1.9f, 0.24f, 8);
            b.Cyl(M.DarkSteel, well, 0.88f, 0f, 0.26f, 0f, 360f, 16, true);
            b.Disc(M.DarkSteel, well + Vector3.up * 0.26f, 0.88f, 16, true);
            b.Cyl(M.Navy,      well, 0.56f, 0.26f, 0.92f, 0f, 360f, 16, true);
            b.Disc(M.Steel,    well + Vector3.up * 0.92f, 0.56f, 16, true);
            // Vertical drill pipe & pressure manifold rising to overhead gantry.
            b.Cyl(M.Steel,     well, 0.22f, 0.92f, 2.75f, 0f, 360f, 12, true);
            b.Cyl(M.CyanGlow,  well, 0.245f, 1.48f, 1.66f, 0f, 360f, 12, true);
            b.Box(M.Hazard,    well + new Vector3(0f, 2.85f, 0f), new Vector3(2.4f, 0.16f, 0.22f));
            b.Box(M.DarkSteel, well + new Vector3(-1.12f, 1.45f, 0f), new Vector3(0.14f, 2.90f, 0.18f));
            b.Box(M.DarkSteel, well + new Vector3( 1.12f, 1.45f, 0f), new Vector3(0.14f, 2.90f, 0.18f));

            // Twin tall stainless meltwater filtration & buffer tanks on the right (+x) wall with cyan sight-gauges.
            AddVerticalTank(b, new Vector3(3.35f, FY,  1.20f), 0.68f, 2.75f, M.Steel, M.Navy, M.CyanGlow);
            AddVerticalTank(b, new Vector3(3.35f, FY, -0.95f), 0.68f, 2.75f, M.Steel, M.Navy, M.CyanGlow);
            // Manifold feed pipes from wellhead to both meltwater tanks.
            b.Beam(M.Steel, well + new Vector3(0.22f, 1.95f, 0f), new Vector3(3.35f, FY + 2.25f,  1.20f), 0.10f);
            b.Beam(M.Steel, well + new Vector3(0.22f, 1.70f, 0f), new Vector3(3.35f, FY + 2.25f, -0.95f), 0.10f);
            b.Beam(M.Steel, new Vector3(3.35f, FY + 0.85f, 1.20f), new Vector3(3.35f, FY + 0.85f, -0.95f), 0.10f);

            // Thermal heat-exchanger unit on the far-left wall (copper coils + steel housing).
            b.Box(M.DarkSteel, new Vector3(-3.45f, FY + 0.85f, 1.45f), new Vector3(0.95f, 1.70f, 1.65f));
            for (int f = 0; f < 5; f++)
                b.Box(M.Copper, new Vector3(-2.95f, FY + 0.42f + f * 0.28f, 1.45f), new Vector3(0.10f, 0.12f, 1.35f));
            b.Beam(M.Copper, new Vector3(-3.15f, FY + 1.55f, 1.45f), well + new Vector3(-0.22f, 1.45f, 0f), 0.08f);

            // Pump control console & stool on the near-left.
            AddConsole(b, new Vector3(-3.55f, FY, -1.20f), 90f, 1.45f, M.CyanGlow);
            AddStool(b,   new Vector3(-2.65f, FY, -1.20f), M.Cushion);
        }
    }

    /// <summary>
    /// Atmosphere Processor (Oxygen Processor / Atmospheric Condenser): twin MOXIE/electrolysis pressure-vessel towers,
    /// horizontal O2/N2 buffer tanks, multi-stage atmospheric compressor skid with ceiling intake plenum, and gas console.
    /// </summary>
    public sealed class AtmosphereProcessorInteriorLayout : EnclosedRectInteriorBase
    {
        public override string BuildingName => "Atmosphere Processor";
        public override string Hint => "Cryogenic O2 synthesis hall: electrolysis towers, buffer tanks, intake compressors and gas-purity console.";
        protected override float HX => 4.5f;
        protected override float HZ => 3.2f;
        protected override float Ceil => 3.6f;
        protected override Color LightColor => new Color(0.90f, 0.96f, 1.0f);

        static readonly InteriorSpot[] RoomSpots =
        {
            new InteriorSpot(SeatPose.Sit,  "Gas-purity console", new Vector3(-2.60f, 0.08f, -1.25f), 0.50f, Vector3.left, 0f, -0.45f, -1.15f),
            new InteriorSpot(SeatPose.None, "Electrolysis bay W", new Vector3(-1.55f, 0.08f,  0.80f), 0f, Vector3.left),
            new InteriorSpot(SeatPose.None, "Compressor skid",    new Vector3( 0.00f, 0.08f, -0.45f), 0f, Vector3.forward),
            new InteriorSpot(SeatPose.None, "O2 manifold",        new Vector3( 1.95f, 0.08f,  0.75f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "N2 buffer",          new Vector3( 1.95f, 0.08f, -1.10f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "Airlock check",      new Vector3( 0.00f, 0.08f,  1.65f), 0f, Vector3.forward),
        };
        protected override InteriorSpot[] Spots => RoomSpots;

        protected override void BuildProps(InteriorMeshBuilder b)
        {
            // Twin tall MOXIE / solid-oxide electrolysis pressure towers along the far-left wall.
            AddVerticalTank(b, new Vector3(-3.30f, FY,  1.55f), 0.62f, 2.85f, M.White, M.Navy, M.CyanGlow);
            AddVerticalTank(b, new Vector3(-3.30f, FY, -0.05f), 0.62f, 2.85f, M.White, M.Navy, M.Green);

            // Multi-stage atmospheric compressor skid in the center-far area + overhead intake plenum duct.
            b.Box(M.DarkSteel, new Vector3(-0.15f, FY + 0.16f, 0.55f), new Vector3(2.20f, 0.32f, 1.25f));
            b.Cyl(M.Steel,     new Vector3(-0.65f, FY + 0.32f, 0.55f), 0.36f, 0f, 1.05f, 0f, 360f, 14, true);
            b.Cyl(M.Steel,     new Vector3( 0.35f, FY + 0.32f, 0.55f), 0.36f, 0f, 1.05f, 0f, 360f, 14, true);
            b.Box(M.Copper,    new Vector3(-0.15f, FY + 0.85f, 0.55f), new Vector3(0.75f, 0.42f, 0.55f));
            b.Box(M.DarkSteel, new Vector3(-0.15f, FY + 2.95f, 0.55f), new Vector3(3.40f, 0.42f, 0.65f));
            b.Beam(M.Steel, new Vector3(-0.65f, FY + 1.35f, 0.55f), new Vector3(-0.65f, FY + 2.85f, 0.55f), 0.16f);
            b.Beam(M.Steel, new Vector3( 0.35f, FY + 1.35f, 0.55f), new Vector3( 0.35f, FY + 2.85f, 0.55f), 0.16f);

            // Horizontal high-pressure O2 and N2 storage manifold tanks along the right (+x) wall.
            AddHorizontalTank(b, new Vector3(3.25f, FY + 0.92f,  1.10f), 1.95f, 0.48f, false, M.White, M.CyanGlow);
            AddHorizontalTank(b, new Vector3(3.25f, FY + 0.92f, -1.25f), 1.95f, 0.48f, false, M.Steel, M.Green);
            b.Beam(M.Steel, new Vector3(-3.30f, FY + 2.40f, 1.55f), new Vector3(3.25f, FY + 1.85f, 1.10f), 0.09f);
            b.Beam(M.Steel, new Vector3(-3.30f, FY + 2.20f, -0.05f), new Vector3(3.25f, FY + 1.85f, -1.25f), 0.09f);

            // Gas-purity monitoring console + stool on the near-left.
            AddConsole(b, new Vector3(-3.50f, FY, -1.45f), 90f, 1.40f, M.Screen);
            AddStool(b,   new Vector3(-2.60f, FY, -1.45f), M.Cushion);
        }
    }

    /// <summary>
    /// Waste Recycler: closed-loop biological &amp; water-reclamation bay with dual anaerobic/aerobic bioreactor digesters,
    /// reverse-osmosis &amp; UV water-polishing membrane rack, solid-compost drying hopper, reclaimed-water tank, and bio-safety desk.
    /// </summary>
    public sealed class WasteRecyclerInteriorLayout : EnclosedRectInteriorBase
    {
        public override string BuildingName => "Waste Recycler";
        public override string Hint => "Closed-loop reclamation bay: bioreactor digesters, UV/RO water polishing rack and compost hopper.";
        protected override float HX => 4.3f;
        protected override float HZ => 3.0f;
        protected override float Ceil => 3.4f;
        protected override int FloorMat => M.Tile;
        protected override Color LightColor => new Color(0.94f, 0.96f, 0.92f);

        static readonly InteriorSpot[] RoomSpots =
        {
            new InteriorSpot(SeatPose.Sit,  "Bio-safety console", new Vector3(-2.45f, 0.08f, -1.15f), 0.50f, Vector3.left, 0f, -0.45f, -1.15f),
            new InteriorSpot(SeatPose.None, "Bioreactor bay",     new Vector3(-1.85f, 0.08f,  0.95f), 0f, Vector3.left),
            new InteriorSpot(SeatPose.None, "UV/RO membrane rack",new Vector3( 1.95f, 0.08f,  0.95f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "Compost hopper",     new Vector3( 1.95f, 0.08f, -1.15f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "Center walkway",     new Vector3( 0.00f, 0.08f, -0.25f), 0f, Vector3.forward),
        };
        protected override InteriorSpot[] Spots => RoomSpots;

        protected override void BuildProps(InteriorMeshBuilder b)
        {
            // Dual vertical bioreactor digester drums on the far-left wall with top agitator motors.
            AddVerticalTank(b, new Vector3(-3.15f, FY,  1.45f), 0.58f, 2.35f, M.Steel, M.Hazard, M.Green);
            AddVerticalTank(b, new Vector3(-3.15f, FY,  0.05f), 0.58f, 2.35f, M.Steel, M.Hazard, M.Amber);
            b.Box(M.DarkSteel, new Vector3(-3.15f, FY + 2.52f, 1.45f), new Vector3(0.36f, 0.28f, 0.36f));
            b.Box(M.DarkSteel, new Vector3(-3.15f, FY + 2.52f, 0.05f), new Vector3(0.36f, 0.28f, 0.36f));

            // Reverse-osmosis & UV water-polishing membrane rack on the far-right wall (glowing glass tubes).
            b.Box(M.DarkSteel, new Vector3(3.35f, FY + 1.15f, 0.95f), new Vector3(0.72f, 2.30f, 1.95f));
            for (int k = 0; k < 4; k++)
            {
                float y = FY + 0.52f + k * 0.44f;
                b.Box(M.Glass,    new Vector3(2.98f, y, 0.95f), new Vector3(0.16f, 0.16f, 1.65f));
                b.Box(M.CyanGlow, new Vector3(2.92f, y, 0.95f), new Vector3(0.03f, 0.06f, 1.52f));
            }
            // Overhead transfer pipe from bioreactors to RO rack.
            b.Beam(M.Steel, new Vector3(-3.15f, FY + 2.15f, 0.75f), new Vector3(3.35f, FY + 2.15f, 0.95f), 0.09f);

            // Solid-compost drying hopper with dark fertilizer soil tray on the near-right.
            b.Box(M.DarkSteel, new Vector3(3.20f, FY + 0.58f, -1.15f), new Vector3(1.10f, 1.16f, 1.35f));
            b.Box(M.Soil,      new Vector3(3.20f, FY + 1.18f, -1.15f), new Vector3(0.92f, 0.08f, 1.15f));
            b.Box(M.Steel,     new Vector3(3.20f, FY + 1.75f, -1.15f), new Vector3(1.14f, 0.12f, 1.38f));
            b.Box(M.Amber,     new Vector3(2.64f, FY + 0.85f, -1.15f), new Vector3(0.04f, 0.16f, 0.55f));

            // Reclaimed-water buffer tank beside the far-right airlock flank.
            AddVerticalTank(b, new Vector3(1.65f, FY, 2.15f), 0.42f, 2.05f, M.White, M.CyanGlow, M.CyanGlow);

            // Bio-safety monitoring console + stool on the near-left.
            AddConsole(b, new Vector3(-3.35f, FY, -1.25f), 90f, 1.35f, M.Screen);
            AddStool(b,   new Vector3(-2.45f, FY, -1.25f), M.Cushion);
        }
    }
}
