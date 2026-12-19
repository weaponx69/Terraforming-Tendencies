using GameDevTV.RTS.Units;
using UnityEngine;
using M = GameDevTV.RTS.MainGame.InteriorMats;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// CO2 Collector: pressurized atmospheric-intake &amp; CO2 liquefaction bay with dust-cyclone HEPA bulkhead,
    /// two-stage rotary compressor skids, three horizontal liquefied CO2 accumulator cylinders, cryogenic condenser, and terminal.
    /// </summary>
    public sealed class Co2CollectorInteriorLayout : EnclosedRectInteriorBase
    {
        public override string BuildingName => "CO2 Collector";
        public override string Hint => "CO2 liquefaction bay: dust-cyclone intake plenum, compressors, cryo-accumulators and flow terminal.";
        protected override float HX => 4.2f;
        protected override float HZ => 3.0f;
        protected override float Ceil => 3.4f;
        protected override Color LightColor => new Color(0.95f, 0.92f, 0.86f);

        static readonly InteriorSpot[] RoomSpots =
        {
            new InteriorSpot(SeatPose.Sit,  "Flow terminal",    new Vector3(-2.35f, 0.08f, -1.25f), 0.50f, Vector3.left, 0f, -0.45f, -1.15f),
            new InteriorSpot(SeatPose.None, "Intake plenum",    new Vector3(-1.85f, 0.08f,  0.95f), 0f, Vector3.left),
            new InteriorSpot(SeatPose.None, "CO2 accumulators", new Vector3( 1.75f, 0.08f,  0.40f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "Cryo condenser",   new Vector3( 1.75f, 0.08f, -1.30f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "Center aisle",     new Vector3( 0.00f, 0.08f, -0.10f), 0f, Vector3.forward),
        };
        protected override InteriorSpot[] Spots => RoomSpots;

        protected override void BuildProps(InteriorMeshBuilder b)
        {
            // Left (-x) wall: Atmospheric dust-cyclone & HEPA intake plenum bulkhead with amber louver grates.
            b.Box(M.DarkSteel, new Vector3(-3.35f, FY + 1.35f, 0.95f), new Vector3(0.88f, 2.70f, 2.15f));
            for (int k = 0; k < 5; k++)
                b.Box(M.Amber, new Vector3(-2.89f, FY + 0.55f + k * 0.42f, 0.95f), new Vector3(0.05f, 0.16f, 1.75f));
            // Two-stage rotary compressor skids in front of the intake.
            b.Box(M.DarkSteel, new Vector3(-1.80f, FY + 0.15f, 1.75f), new Vector3(1.15f, 0.30f, 0.90f));
            b.Cyl(M.Steel,     new Vector3(-1.80f, FY + 0.30f, 1.75f), 0.32f, 0f, 0.95f, 0f, 360f, 12, true);
            b.Cyl(M.Copper,    new Vector3(-1.80f, FY + 0.65f, 1.75f), 0.35f, 0f, 0.20f, 0f, 360f, 12, true);

            // Right (+x) wall: Three horizontal liquefied CO2 accumulator cylinders in steel cradles.
            AddHorizontalTank(b, new Vector3(2.95f, FY + 0.72f,  1.25f), 1.65f, 0.38f, false, M.White, M.Amber);
            AddHorizontalTank(b, new Vector3(2.95f, FY + 1.65f,  1.25f), 1.65f, 0.38f, false, M.White, M.Amber);
            AddHorizontalTank(b, new Vector3(2.95f, FY + 0.82f, -1.10f), 1.75f, 0.44f, false, M.Steel, M.Navy);
            // Overhead feed manifold connecting intake compressors to CO2 cylinders.
            b.Beam(M.Steel,  new Vector3(-2.95f, FY + 2.35f, 0.95f), new Vector3(2.95f, FY + 2.35f, 1.25f), 0.10f);
            b.Beam(M.Copper, new Vector3( 2.95f, FY + 2.35f, 1.25f), new Vector3(2.95f, FY + 1.35f, -1.10f), 0.08f);

            // Flow-rate telemetry terminal + stool on the near-left.
            AddConsole(b, new Vector3(-3.25f, FY, -1.25f), 90f, 1.35f, M.Screen);
            AddStool(b,   new Vector3(-2.35f, FY, -1.25f), M.Cushion);
        }
    }

    /// <summary>
    /// Regolith Processor (also Iron Ore Extractor / Basalt Strip-Mine / Deep-Core Mining Laser): heavy industrial
    /// ore-beneficiation &amp; sintering bay with regolith intake hopper, inclined conveyor, magnetic separator drum,
    /// high-temperature sintering furnace with glowing amber viewport, finished alloy ingot rack, and ruggedized operator desk.
    /// </summary>
    public sealed class RegolithProcessorInteriorLayout : EnclosedRectInteriorBase
    {
        public override string BuildingName => "Regolith Processor";
        public override string Hint => "Ore & sintering bay: regolith hopper, conveyor, magnetic separator, sintering furnace and alloy racks.";
        protected override float HX => 4.6f;
        protected override float HZ => 3.3f;
        protected override float Ceil => 3.7f;
        protected override Color LightColor => new Color(1.0f, 0.88f, 0.72f);

        static readonly InteriorSpot[] RoomSpots =
        {
            new InteriorSpot(SeatPose.Sit,  "Smelter desk",     new Vector3(-2.70f, 0.08f, -1.45f), 0.50f, Vector3.left, 0f, -0.45f, -1.15f),
            new InteriorSpot(SeatPose.None, "Hopper & belt",    new Vector3(-1.35f, 0.08f,  0.90f), 0f, Vector3.left),
            new InteriorSpot(SeatPose.None, "Furnace viewport", new Vector3( 1.65f, 0.08f,  0.80f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "Alloy pallets",    new Vector3( 2.15f, 0.08f, -1.35f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "Inspection floor", new Vector3( 0.00f, 0.08f, -0.55f), 0f, Vector3.forward),
        };
        protected override InteriorSpot[] Spots => RoomSpots;

        protected override void BuildProps(InteriorMeshBuilder b)
        {
            // Far-left: Regolith intake hopper filled with raw Martian regolith + inclined conveyor belt.
            b.Box(M.DarkSteel, new Vector3(-3.35f, FY + 0.95f, 1.55f), new Vector3(1.35f, 1.90f, 1.45f));
            b.Box(M.Regolith,  new Vector3(-3.35f, FY + 1.85f, 1.55f), new Vector3(1.12f, 0.30f, 1.22f));
            b.Box(M.Hazard,    new Vector3(-2.65f, FY + 0.25f, 1.55f), new Vector3(0.08f, 0.32f, 1.35f));
            // Inclined conveyor truss running toward the central magnetic ore separator drum.
            b.Beam(M.DarkSteel, new Vector3(-2.65f, FY + 0.65f, 1.55f), new Vector3(-0.35f, FY + 1.45f, 0.95f), 0.38f);
            b.Beam(M.Regolith,  new Vector3(-2.55f, FY + 0.86f, 1.55f), new Vector3(-0.45f, FY + 1.64f, 0.95f), 0.22f);

            // Central rotary crusher / magnetic iron-ore separator drum.
            b.Box(M.DarkSteel, new Vector3(0.10f, FY + 0.55f, 0.95f), new Vector3(1.25f, 1.10f, 1.15f));
            b.Cyl(M.Steel,     new Vector3(0.10f, FY + 1.10f, 0.95f), 0.46f, 0f, 0.85f, 0f, 360f, 14, true);
            b.Cyl(M.Copper,    new Vector3(0.10f, FY + 1.35f, 0.95f), 0.49f, 0f, 0.25f, 0f, 360f, 14, true);

            // Far-right: High-temperature microwave/arc sintering furnace with glowing amber viewport & exhaust flue.
            b.Box(M.DarkSteel, new Vector3(3.35f, FY + 1.35f, 1.15f), new Vector3(1.35f, 2.70f, 1.85f));
            b.Box(M.Steel,     new Vector3(2.65f, FY + 1.35f, 1.15f), new Vector3(0.08f, 1.10f, 1.25f));
            b.Box(M.Grow,      new Vector3(2.59f, FY + 1.35f, 1.15f), new Vector3(0.04f, 0.62f, 0.92f));
            b.Cyl(M.DarkSteel, new Vector3(3.35f, FY + 2.70f, 1.15f), 0.34f, 0f, 0.95f, 0f, 360f, 12, true);
            AddHazardStrip(b, 2.25f, 1.15f, 0.38f, 1.70f, 4);

            // Near-right: Finished alloy ingot & structural beam pallet rack.
            AddShelfUnit(b, new Vector3(3.60f, FY, -1.40f), -90f, 1.55f, 1.95f, 0.60f, M.Steel);

            // Near-left: Ruggedized operator control desk + stool.
            AddConsole(b, new Vector3(-3.60f, FY, -1.45f), 90f, 1.40f, M.Amber);
            AddStool(b,   new Vector3(-2.70f, FY, -1.45f), M.Cushion);
        }
    }

    /// <summary>
    /// Sabatier Plant (also Gas Well): chemical propellant-synthesis bay with central insulated catalytic Sabatier
    /// reactor column, twin frost-white cryogenic CH4 (methane) &amp; LOX vertical storage vessels, H2O condenser drum,
    /// and explosion-proof process control console.
    /// </summary>
    public sealed class SabatierPlantInteriorLayout : EnclosedRectInteriorBase
    {
        public override string BuildingName => "Sabatier Plant";
        public override string Hint => "Propellant synthesis bay: catalytic Sabatier reactor, cryogenic CH4/LOX tanks and process controls.";
        protected override float HX => 4.6f;
        protected override float HZ => 3.3f;
        protected override float Ceil => 3.7f;
        protected override Color LightColor => new Color(0.92f, 0.95f, 1.0f);

        static readonly InteriorSpot[] RoomSpots =
        {
            new InteriorSpot(SeatPose.Sit,  "Process console",   new Vector3(-2.65f, 0.08f, -1.40f), 0.50f, Vector3.left, 0f, -0.45f, -1.15f),
            new InteriorSpot(SeatPose.None, "Catalytic reactor", new Vector3(-1.35f, 0.08f,  0.40f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "CH4 cryo-tank",     new Vector3( 1.95f, 0.08f,  1.10f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "LOX cryo-tank",     new Vector3( 1.95f, 0.08f, -1.05f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "Condenser drum",    new Vector3(-1.85f, 0.08f,  1.65f), 0f, Vector3.left),
        };
        protected override InteriorSpot[] Spots => RoomSpots;

        protected override void BuildProps(InteriorMeshBuilder b)
        {
            // Central insulated catalytic Sabatier reactor column with glowing thermal bands & hazard perimeter.
            Vector3 rx = new Vector3(-0.15f, FY, 0.45f);
            AddHazardStrip(b, rx.x, rx.z - 0.95f, 1.8f, 0.22f, 8);
            AddVerticalTank(b, rx, 0.68f, 2.95f, M.DarkSteel, M.Copper, M.Amber);
            b.Cyl(M.Grow, rx, 0.705f, 1.45f, 1.56f, 0f, 360f, 16, true);

            // Twin frost-white insulated cryogenic CH4 (methane) & LOX vertical storage vessels on the right (+x) wall.
            AddVerticalTank(b, new Vector3(3.35f, FY,  1.20f), 0.72f, 2.90f, M.White, M.Amber,    M.Amber);
            AddVerticalTank(b, new Vector3(3.35f, FY, -1.05f), 0.72f, 2.90f, M.White, M.CyanGlow, M.CyanGlow);

            // Heavy overhead cryo transfer piping from Sabatier column to CH4 & LOX vessels.
            b.Beam(M.Steel,  rx + new Vector3(0.45f, 2.55f, 0f), new Vector3(3.35f, FY + 2.55f,  1.20f), 0.11f);
            b.Beam(M.Steel,  rx + new Vector3(0.45f, 2.25f, 0f), new Vector3(3.35f, FY + 2.55f, -1.05f), 0.11f);

            // H2O recovery condenser drum & heat-exchanger on the far-left.
            AddVerticalTank(b, new Vector3(-3.35f, FY, 1.55f), 0.54f, 2.25f, M.Steel, M.Navy, M.CyanGlow);
            b.Beam(M.Copper, new Vector3(-3.35f, FY + 2.05f, 1.55f), rx + new Vector3(-0.45f, 2.05f, 0f), 0.09f);

            // Explosion-proof process control console + stool on the near-left.
            AddConsole(b, new Vector3(-3.55f, FY, -1.40f), 90f, 1.45f, M.CyanGlow);
            AddStool(b,   new Vector3(-2.65f, FY, -1.40f), M.Cushion);
        }
    }

    /// <summary>
    /// GHG Factory (Greenhouse-Gas Factory): industrial terraforming super-GHG synthesis hall with twin tall fluorocarbon
    /// reaction columns, catalytic scrubber towers, massive overhead exhaust-stack plenum header ducting, mineral feedstock
    /// hoppers, and atmospheric-warming telemetry desk.
    /// </summary>
    public sealed class GhgFactoryInteriorLayout : EnclosedRectInteriorBase
    {
        public override string BuildingName => "GHG Factory";
        public override string DisplayName => "Greenhouse-Gas Factory";
        public override string MenuName => "GHG Factory";
        public override string Hint => "Terraforming synthesis hall: fluorocarbon reaction columns, scrubbers, exhaust plenum and warming desk.";
        protected override float HX => 4.7f;
        protected override float HZ => 3.4f;
        protected override float Ceil => 3.8f;
        protected override Color LightColor => new Color(1.0f, 0.89f, 0.74f);

        static readonly InteriorSpot[] RoomSpots =
        {
            new InteriorSpot(SeatPose.Sit,  "Warming telemetry", new Vector3(-2.75f, 0.08f, -1.45f), 0.50f, Vector3.left, 0f, -0.45f, -1.15f),
            new InteriorSpot(SeatPose.None, "Reaction column A", new Vector3(-1.35f, 0.08f,  0.85f), 0f, Vector3.forward),
            new InteriorSpot(SeatPose.None, "Reaction column B", new Vector3( 1.35f, 0.08f,  0.85f), 0f, Vector3.forward),
            new InteriorSpot(SeatPose.None, "Scrubber bay",      new Vector3( 2.15f, 0.08f, -1.25f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "Center walkway",    new Vector3( 0.00f, 0.08f, -0.60f), 0f, Vector3.forward),
        };
        protected override InteriorSpot[] Spots => RoomSpots;

        protected override void BuildProps(InteriorMeshBuilder b)
        {
            // Twin tall super-GHG fluorocarbon synthesis reaction columns flanking the center-far bay.
            AddVerticalTank(b, new Vector3(-1.85f, FY, 1.35f), 0.64f, 3.05f, M.DarkSteel, M.Hazard, M.Amber);
            AddVerticalTank(b, new Vector3( 1.85f, FY, 1.35f), 0.64f, 3.05f, M.DarkSteel, M.Hazard, M.Amber);
            b.Cyl(M.Grow, new Vector3(-1.85f, FY, 1.35f), 0.665f, 1.80f, 1.92f, 0f, 360f, 16, true);
            b.Cyl(M.Grow, new Vector3( 1.85f, FY, 1.35f), 0.665f, 1.80f, 1.92f, 0f, 360f, 16, true);

            // Massive overhead exhaust-stack plenum header ducting connecting both columns into the roof stack.
            b.Box(M.DarkSteel, new Vector3(0f, FY + 3.18f, 1.35f), new Vector3(4.90f, 0.48f, 0.72f));
            b.Cyl(M.Steel,     new Vector3(0f, FY + 3.35f, 1.35f), 0.42f, 0f, 0.45f, 0f, 360f, 14, true);

            // Right (+x) wall: Catalytic scrubber tower & mineral-fluorine feedstock hopper.
            AddVerticalTank(b, new Vector3(3.55f, FY, -0.05f), 0.58f, 2.65f, M.Steel, M.Copper, M.Green);
            b.Box(M.DarkSteel, new Vector3(3.55f, FY + 0.85f, -1.65f), new Vector3(1.15f, 1.70f, 1.25f));
            b.Box(M.Regolith,  new Vector3(3.55f, FY + 1.65f, -1.65f), new Vector3(0.95f, 0.22f, 1.05f));
            b.Beam(M.Copper, new Vector3(3.55f, FY + 2.40f, -0.05f), new Vector3(1.85f, FY + 2.85f, 1.35f), 0.11f);

            // Far-left: High-pressure gas blending manifold & status rack.
            AddServerRack(b, new Vector3(-3.75f, FY, 1.35f), 90f, 0.90f, 2.25f, 0.62f);

            // Near-left: Atmospheric-warming telemetry desk + stool.
            AddConsole(b, new Vector3(-3.65f, FY, -1.45f), 90f, 1.48f, M.Amber);
            AddStool(b,   new Vector3(-2.75f, FY, -1.45f), M.Cushion);
        }
    }

    /// <summary>
    /// Parameterized enclosed 3D Nuclear Reactor Hall for both Small Nuclear Reactor and Colony Reactor
    /// (plus Geothermal Generator / Magnetic Shield Generator): reinforced cylindrical containment vessel behind
    /// lead-glass shielding with cool cyan core glow, control-rod gantry, coolant loops, turbine/Stirling generator,
    /// and radiation-shielded master control console with dual operator seats.
    /// </summary>
    public sealed class ReactorInteriorLayout : EnclosedRectInteriorBase
    {
        readonly string bldgName;
        readonly string displayName;
        readonly bool heavyTier;

        public ReactorInteriorLayout(string buildingName, string displayName, bool heavyTier)
        {
            bldgName = buildingName;
            this.displayName = displayName;
            this.heavyTier = heavyTier;
        }

        public override string BuildingName => bldgName;
        public override string DisplayName => displayName;
        public override string MenuName => displayName;
        public override string Hint => heavyTier
            ? "Colony Reactor hall: shielded fission containment core, primary coolant loops, turbines and master console."
            : "Small Nuclear Reactor bay: shielded containment core, heat-exchanger loops, generator and control console.";

        protected override float HX => heavyTier ? 4.9f : 4.5f;
        protected override float HZ => heavyTier ? 3.5f : 3.2f;
        protected override float Ceil => heavyTier ? 3.9f : 3.6f;
        protected override Color LightColor => new Color(0.86f, 0.94f, 1.0f);

        static readonly InteriorSpot[] SmallSpots =
        {
            new InteriorSpot(SeatPose.Sit,  "Reactor console A", new Vector3(-2.55f, 0.08f, -1.30f), 0.50f, Vector3.left, 0f, -0.45f, -1.15f),
            new InteriorSpot(SeatPose.Sit,  "Reactor console B", new Vector3(-2.55f, 0.08f,  0.40f), 0.50f, Vector3.left, 0f, -0.45f, -1.15f),
            new InteriorSpot(SeatPose.None, "Core observation",  new Vector3( 0.00f, 0.08f, -1.35f), 0f, Vector3.forward),
            new InteriorSpot(SeatPose.None, "Coolant manifold",  new Vector3( 2.10f, 0.08f,  0.90f), 0f, Vector3.right),
            new InteriorSpot(SeatPose.None, "Generator bay",     new Vector3( 2.10f, 0.08f, -1.25f), 0f, Vector3.right),
        };
        protected override InteriorSpot[] Spots => SmallSpots;

        protected override void BuildProps(InteriorMeshBuilder b)
        {
            // Central-far reinforced cylindrical reactor containment vessel with glowing cyan Cherenkov/coolant core window.
            Vector3 core = new Vector3(0.15f, FY, 0.75f);
            float coreR = heavyTier ? 1.05f : 0.85f;
            float coreH = heavyTier ? 3.25f : 2.95f;
            AddHazardStrip(b, core.x, core.z - coreR - 0.35f, coreR * 2.5f, 0.28f, 8);
            // Shielded concrete/steel biological pedestal.
            b.Cyl(M.DarkSteel, core, coreR * 1.15f, 0f, 0.42f, 0f, 360f, 18, true);
            b.Disc(M.DarkSteel, core + Vector3.up * 0.42f, coreR * 1.15f, 18, true);
            // Containment vessel body + glowing cyan core viewport ring + radiation hazard collar.
            b.Cyl(M.Steel,    core, coreR, 0.42f, coreH - 0.45f, 0f, 360f, 18, true);
            b.Cyl(M.CyanGlow, core, coreR + 0.025f, 1.15f, 1.65f, 0f, 360f, 18, true);
            b.Cyl(M.Glass,    core, coreR + 0.045f, 1.08f, 1.72f, 0f, 360f, 18, true);
            b.Cyl(M.Hazard,   core, coreR + 0.03f, 0.48f, 0.62f, 0f, 360f, 18, true);
            b.Cyl(M.Hazard,   core, coreR + 0.03f, coreH - 0.62f, coreH - 0.48f, 0f, 360f, 18, true);
            // Control-rod actuator head & overhead gantry frame.
            b.Cyl(M.DarkSteel, core, coreR * 0.65f, coreH - 0.45f, coreH, 0f, 360f, 14, true);
            b.Box(M.Hazard,    core + new Vector3(0f, coreH + 0.14f, 0f), new Vector3(coreR * 2.6f, 0.16f, 0.24f));

            // Right (+x) wall: Primary/secondary coolant heat-exchanger loop & turbine/Stirling power generator housing.
            float rx = HX - 1.10f;
            AddVerticalTank(b, new Vector3(rx, FY, 1.35f), 0.58f, 2.65f, M.Steel, M.Copper, M.CyanGlow);
            b.Box(M.DarkSteel, new Vector3(rx, FY + 0.85f, -1.05f), new Vector3(1.15f, 1.70f, 1.95f));
            b.Cyl(M.Copper,    new Vector3(rx - 0.45f, FY + 1.05f, -1.05f), 0.26f, -0.35f, 0.35f, 0f, 360f, 12, true);
            b.Box(M.Green,     new Vector3(rx - 0.59f, FY + 1.48f, -0.55f), new Vector3(0.03f, 0.12f, 0.45f));
            // Coolant pipes bridging the core to the heat exchanger and generator.
            b.Beam(M.Copper, core + new Vector3(coreR * 0.8f, 2.15f, 0f), new Vector3(rx, FY + 2.25f, 1.35f), 0.12f);
            b.Beam(M.Steel,  new Vector3(rx, FY + 1.55f, 1.35f), new Vector3(rx, FY + 1.55f, -1.05f), 0.12f);

            // Left (-x) wall: Radiation-shielded master control console with dual operator stations & status rack.
            float lx = -HX + 1.00f;
            AddConsole(b, new Vector3(lx, FY, -1.30f), 90f, 1.45f, M.CyanGlow);
            AddStool(b,   new Vector3(lx + 0.90f, FY, -1.30f), M.Navy);
            AddConsole(b, new Vector3(lx, FY,  0.40f), 90f, 1.45f, M.Screen);
            AddStool(b,   new Vector3(lx + 0.90f, FY,  0.40f), M.Navy);
            AddServerRack(b, new Vector3(lx, FY, 1.85f), 90f, 0.85f, 2.15f, 0.58f);
        }
    }
}
