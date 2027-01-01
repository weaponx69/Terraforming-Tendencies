using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    public enum MainGameResearchTier { Tier1 = 1, Tier2 = 2, Tier3 = 3 }

    public enum MainGameResearchId
    {
        None = 0,
        FasterBuild = 1,
        LongerPowerReach = 2,
        ExtraScanType = 3,
        /// <summary>Survey paint overage costs 25% fewer colony days per extra hex.</summary>
        ExtendedSurvey = 4,
        // PK 26 research tree (APPROVED 2026-12-04, Brian t9u/t13u). Appended: saves store the int.
        /// <summary>Survival: the Science Lab. Brian 2026-12-16 (t690u): no research needed; the card opens after the beds
        /// goal and this node is granted when the first lab is finished, so AnyOf ScienceLab still means "a lab exists".</summary>
        ScienceLab = 5,
        /// <summary>ISRU: unlocks the Regolith Processor.</summary>
        RegolithProcessing = 6,
        /// <summary>ISRU: unlocks the Sabatier Plant and, with it, the CO2 Collector (Brian t14u: no CO2 building before the thing that needs it).</summary>
        SabatierFuel = 7,
        /// <summary>Industry: unlocks the Small Nuclear Reactor (storm-proof power). Needs an ISRU node.</summary>
        SmallNuclearReactor = 8,
        // PK 26 steps (c)-(d) Mobility tier. Appended: saves store the int.
        /// <summary>Mobility: the pressurized rover (founding trips and supply runs to neighboring non-polar sectors).</summary>
        PressurizedRover = 9,
        /// <summary>Mobility: the methane/oxygen hopper (the polar caps).</summary>
        Hopper = 10,
        /// <summary>Mobility: sintered-regolith roads and landing pads (trips burn half the fuel, 1 shift faster).</summary>
        SinteredRoads = 11,
        // PK 32 (b) reactor tiers (APPROVED 2026-12-05, Brian t81u). Appended: saves store the int.
        /// <summary>Industry: unlocks the tier 3 Colony Reactor. After Keep Playing, needs a finished Small Nuclear Reactor.</summary>
        ColonyReactor = 12,
        // PK t601u Earth Dependence — local recipes that clear late meter categories (buildings land with t607).
        /// <summary>Fabrication: local electronics / printed circuits. Clears Earth Dependence Electronics.</summary>
        LocalElectronics = 13,
        /// <summary>Colony: local medicine production. Clears Earth Dependence Medicine.</summary>
        LocalMedicine = 14,
        // PK t607u expanded tree (APPROVED 2026-12-13; built 2026-12-15 with STARTING VALUES). Appended: saves store the int.
        /// <summary>Engineering: shows which buildings sit on ground that softens after the thaw.</summary>
        GroundSurvey = 15,
        /// <summary>Engineering: pile foundations before the thaw (after the thaw piling stays open to everyone).</summary>
        PiledFoundations = 16,
        /// <summary>Fabrication: printed spare parts from regolith feedstock. Clears Earth Dependence Spare parts (with a Regolith Processor).</summary>
        PrintedParts = 17,
        /// <summary>ISRU: Regolith Processors make more iron.</summary>
        IronFromRegolith = 18,
        // Planned t607u nodes: shown in the tree, not researchable yet (no producer or consumer in the game). See MainGameTechNode.Planned.
        WaterRecycling = 19,
        AlgaeFood = 20,
        SteelAndGlass = 21,
        LocalSolarPanels = 22,
        MachineShop = 23,
        TrackedVehicles = 24,
        Levees = 25,
        HabitatRelocation = 26,
        GreenhouseGasFactories = 27,
        AtmosphericProcessor88 = 28,
        MicrobeSeeding = 29,
        OutdoorCrops = 30,
        MarsBornTraining = 31,
        MedicalBay = 32,
        SelfSustainingPopulation = 33,
        // Brian 2026-12-16 (t690u): the Company Orbital Scan satellite card comes from research. Appended: saves store the int.
        /// <summary>Survival: seats the Orbital Scan card. STARTING VALUE 2 pts, awaiting Brian's review.</summary>
        OrbitalScan = 34,
        // Brian 2026-12-17 (t821u): research-gate environmental terraforming projects behind Science Lab. Appended.
        /// <summary>Terraforming: unlocks the Graphene disk loft warming project (+30C).</summary>
        NanorodAerosols = 35,
        /// <summary>Terraforming: unlocks Orbital mirror, Comet / ammonia import, and L1 Magnetic shield.</summary>
        OrbitalEngineering = 36,
        // PR B (Item 74, approved 2026-12-19): 4-tier inter-camp transport ladder. Appended: saves store the int.
        /// <summary>Mobility Tier 1: unmanned electric Autonomous Cargo Flatbed Rover for early inter-camp supply convoys.</summary>
        AutonomousFlatbed = 37,
        /// <summary>Mobility Tier 4: Mars Rail / Maglev Line between founded camps — zero-methane electric convoys.</summary>
        MarsRail = 38,
        /// <summary>Realistic terraforming Stage 7 (approved Brian 2026-12-19): unlocks Soil perchlorate treatment works at each camp.</summary>
        SoilTreatment = 39,
        /// <summary>Retired in HGW-409 stage 11; the slot stays so older saves load.</summary>
        SolarSails = 40,
        // HGW-421 (Brian 2026-12-30): 3-tier Medical Tech progression across Ages I-III. Appended so saved ints never shift.
        /// <summary>Age I Medical Tech: Radiation Triage & Field Medbay (-35% sickness duration, -40% cosmic-ray dose, reduced outbreak spread).</summary>
        RadiationTriage = 41,
        /// <summary>Age II Medical Tech: Automated Trauma Clinics (-60% sickness duration, -70% cosmic-ray dose, automatic clinic recovery).</summary>
        AutomatedTraumaClinics = 42,
        /// <summary>Age III Medical Tech: Gene & Nanomedicine (prevents major outbreaks, 90% radiation/disaster resilience, rapid auto-heal).</summary>
        GeneNanomedicine = 43,
    }

    /// <summary>PK 26 tiers, in tree order.</summary>
    /// <summary>Tree branches, in the order the research picker shows them (PK 26 + t607u). Not saved.</summary>
    public enum MainGameTechTier { Survival = 0, Isru = 1, Mobility = 2, Industry = 3, Fabrication = 4, Engineering = 5, Terraforming = 6, Colony = 7 }

    /// <summary>One researchable node in the PK 26 tree.</summary>
    public sealed class MainGameTechNode
    {
        public MainGameResearchId Id;
        public string Name;
        public MainGameTechTier Tier;
        /// <summary>Research points to finish (one point per shift from the landing kit's field bench).</summary>
        public int Points;
        /// <summary>Any one of these must be done first (empty = none).</summary>
        public MainGameResearchId[] AnyOf = System.Array.Empty<MainGameResearchId>();
        /// <summary>Needs a finished Science Lab at the camp (PK 26: a Scientist with no lab cannot run these).</summary>
        public bool NeedsLab;
        /// <summary>Buildings this node puts in the hand.</summary>
        public MainGameBuildingId[] Unlocks = System.Array.Empty<MainGameBuildingId>();
        string what = "";
        public string What
        {
            get
            {
                if (!MainGameRealisticPlanetData.Enabled) return what;
                switch (Id)
                {
                    case MainGameResearchId.GreenhouseGasFactories: return "Polar CO2 release project and the optional, fluorine-limited Greenhouse-Gas Factory building";
                    case MainGameResearchId.NanorodAerosols: return "Graphene disk loft project (+30°C) and Expand aerosol capacity for later warming. Electrolysis splits CO2 from Martian air, with no regolith mining: graphene disks trap heat and block some UV, and a little oxygen is released";
                    case MainGameResearchId.OrbitalEngineering: return "Orbital mirror, Comet import program and optional L1 Magnetic shield projects";
                    case MainGameResearchId.SoilTreatment: return "Soil perchlorate treatment works that clean each camp's farmland";
                    case MainGameResearchId.MicrobeSeeding: return "Pioneer microbes, Seed diatoms, Seed lichen and moss, Aerogel cover and Oxygen dome projects";
                    case MainGameResearchId.OutdoorCrops: return "Seed hardy plants project (from 2 kPa O2; outdoor plant cover and most of the oxygen)";
                    default: return what;
                }
            }
            set => what = value;
        }
        /// <summary>
        /// t607u: non-empty = the node is listed in the tree but cannot be researched yet, because its building or effect would have
        /// no producer or no consumer in the game (Brian's rule). The text is the dev reason (kept out of the player's row).
        /// </summary>
        public string Planned = "";
        public bool IsPlanned => !string.IsNullOrEmpty(Planned);
    }

    /// <summary>
    /// t607u expanded tree: effect numbers for the new research nodes. STARTING VALUES (2026-12-15) awaiting Brian's review.
    /// Point costs, prerequisites and order live in <see cref="MainGameTechTree.Nodes"/>; nothing else hard-codes them.
    /// </summary>
    public static class MainGameTechData
    {
        /// <summary>Iron from Regolith: extra iron each staffed, powered Regolith Processor makes a week (base 1).</summary>
        public const int IronFromRegolithBonusPerWeek = 1;
    }

    public static class MainGameTechTree
    {
        public static readonly MainGameTechNode[] Nodes =
        {
            new() { Id = MainGameResearchId.ScienceLab, Name = "Science Lab", Tier = MainGameTechTier.Survival, Points = 2,
                Unlocks = new[] { MainGameBuildingId.ScienceLab }, What = "Science Lab building (no research needed): a Scientist on shift makes research points" },
            new() { Id = MainGameResearchId.FasterBuild, Name = "Faster Build", Tier = MainGameTechTier.Survival, Points = 2, What = "Builds need 25% fewer crew-hours" },
            new() { Id = MainGameResearchId.LongerPowerReach, Name = "Longer Power Reach", Tier = MainGameTechTier.Survival, Points = 3, What = "Power reaches 3 tiles" },
            new() { Id = MainGameResearchId.ExtraScanType, Name = "Extra Scan Type", Tier = MainGameTechTier.Survival, Points = 2, What = "Scans name deposit types" },
            new() { Id = MainGameResearchId.ExtendedSurvey, Name = "Extended Survey", Tier = MainGameTechTier.Survival, Points = 2, What = "EVA suits carry 25% more suit-hours for long surveys" },
            // Brian 2026-12-16 (t690u): the satellite card must be researched first. 2 pts is a STARTING VALUE awaiting Brian's review.
            new() { Id = MainGameResearchId.OrbitalScan, Name = "Orbital Scan", Tier = MainGameTechTier.Survival, Points = 2, NeedsLab = true,
                What = "Company Orbital Scan card: the satellite pings hidden ice and deposits" },
            new() { Id = MainGameResearchId.RegolithProcessing, Name = "Regolith Processing", Tier = MainGameTechTier.Isru, Points = 6, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.ScienceLab },
                Unlocks = new[] { MainGameBuildingId.RegolithProcessor }, What = "Regolith Processor: Materials and iron from the soil" },
            new() { Id = MainGameResearchId.SabatierFuel, Name = "Sabatier Fuel", Tier = MainGameTechTier.Isru, Points = 8, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.ScienceLab },
                Unlocks = new[] { MainGameBuildingId.SabatierPlant, MainGameBuildingId.Co2Collector },
                What = "Sabatier Plant (CO2 + ice to methane and oxygen fuel) and the CO2 Collector that feeds it" },
            new() { Id = MainGameResearchId.SmallNuclearReactor, Name = "Small Nuclear Reactor", Tier = MainGameTechTier.Industry, Points = 10, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.RegolithProcessing, MainGameResearchId.SabatierFuel },
                Unlocks = new[] { MainGameBuildingId.SmallReactor }, What = "Storm-proof power for processors, collectors and the Sabatier Plant" },
            new() { Id = MainGameResearchId.AutonomousFlatbed, Name = "Autonomous Cargo Flatbed Rover", Tier = MainGameTechTier.Mobility, Points = 3, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.ScienceLab },
                What = "Unmanned electric cargo flatbed (Planet Map: 4 iron + 10 Materials). Zero-fuel supply convoys between camps" },
            new() { Id = MainGameResearchId.PressurizedRover, Name = "Pressurized Rover", Tier = MainGameTechTier.Mobility, Points = 6, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.SabatierFuel },
                What = "Pressurized rover (build on the Planet Map: iron + Materials). Burns methane + oxygen to found camps next door and run supplies" },
            new() { Id = MainGameResearchId.Hopper, Name = "Hopper", Tier = MainGameTechTier.Mobility, Points = 10, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.PressurizedRover },
                What = "Hopper (build on the Planet Map: iron + Materials). A methane/oxygen hop that reaches the polar caps" },
            new() { Id = MainGameResearchId.SinteredRoads, Name = "Sintered Roads and Pads", Tier = MainGameTechTier.Mobility, Points = 6, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.PressurizedRover },
                What = "Roads and landing pads: trips and supply runs burn half the fuel and take 7 days less" },
            new() { Id = MainGameResearchId.MarsRail, Name = "Mars Rail / Maglev Line", Tier = MainGameTechTier.Mobility, Points = 14, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.Hopper, MainGameResearchId.SinteredRoads },
                What = "Electric maglev rail between two founded camps (30 iron + 50 Materials per link). Zero-methane instant high-capacity convoys" },
            new() { Id = MainGameResearchId.ColonyReactor, Name = "Colony Reactor", Tier = MainGameTechTier.Industry, Points = MainGameData.ColonyReactorResearchPoints, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.SmallNuclearReactor },
                Unlocks = new[] { MainGameBuildingId.ColonyReactor }, What = "Tier 3 reactor (power 5) for the industrial base, with wider rings" },
            new() { Id = MainGameResearchId.IronFromRegolith, Name = "Iron from Regolith", Tier = MainGameTechTier.Isru, Points = 6, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.RegolithProcessing },
                What = "+1 iron every 7 days from each Regolith Processor (2 in all)" },
            new() { Id = MainGameResearchId.WaterRecycling, Name = "Water Recycling", Tier = MainGameTechTier.Isru, Points = 6, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.ScienceLab }, What = "Recycle drinking water",
                Planned = "No consumer: drinking water is already local ice at 1 unit a colonist every 7 days, so there is nothing to save yet." },
            new() { Id = MainGameResearchId.AlgaeFood, Name = "Algae Food", Tier = MainGameTechTier.Isru, Points = 8, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.WaterRecycling }, What = "Algae vats for food",
                Planned = "Needs a new algae vat building (and its water feed from Water Recycling); food is already local from greenhouses and hydro racks." },
            new() { Id = MainGameResearchId.SteelAndGlass, Name = "Steel and Glass", Tier = MainGameTechTier.Isru, Points = 10, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.IronFromRegolith }, What = "Steel and glass from local iron and silica: unlocks Foundry steel printing tier" },
            new() { Id = MainGameResearchId.LocalSolarPanels, Name = "Local Solar Panels", Tier = MainGameTechTier.Isru, Points = 10, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.SteelAndGlass }, What = "Make solar panels on Mars",
                Planned = "No producer: needs Steel and Glass first (and landed panels already count as local power gear)." },
            new() { Id = MainGameResearchId.PrintedParts, Name = "3D-Printed Parts", Tier = MainGameTechTier.Fabrication, Points = 8, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.RegolithProcessing },
                What = "Spare parts printed from regolith: no Earth spare-parts drops" },
            new() { Id = MainGameResearchId.MachineShop, Name = "Machine Shop", Tier = MainGameTechTier.Fabrication, Points = 10, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.PrintedParts }, What = "Machine Shop building",
                Planned = "No consumer: spare parts are not a stocked resource yet (repairs cost crew-hours), so a shop would make nothing anyone uses." },
            new() { Id = MainGameResearchId.LocalElectronics, Name = "Electronics", Tier = MainGameTechTier.Fabrication, Points = 14, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.PrintedParts },
                What = "Local circuits and controllers: no Earth electronics drops" },
            new() { Id = MainGameResearchId.LocalMedicine, Name = "Medicine", Tier = MainGameTechTier.Fabrication, Points = 14, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.PrintedParts },
                What = "Local medicine: no Earth medical drops" },
            new() { Id = MainGameResearchId.GroundSurvey, Name = "Ground Survey", Tier = MainGameTechTier.Engineering, Points = 4, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.ScienceLab },
                What = "Shows which buildings stand on ground that softens after the thaw" },
            new() { Id = MainGameResearchId.PiledFoundations, Name = "Piled Foundations", Tier = MainGameTechTier.Engineering, Points = 6, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.GroundSurvey },
                What = "Pile foundations before the thaw (building menu)" },
            new() { Id = MainGameResearchId.TrackedVehicles, Name = "Tracked Vehicles", Tier = MainGameTechTier.Engineering, Points = 8, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.PiledFoundations }, What = "Wide-track rovers for soft ground",
                Planned = "No consumer: soft ground does not slow the rover or hopper yet." },
            new() { Id = MainGameResearchId.Levees, Name = "Levees", Tier = MainGameTechTier.Engineering, Points = 6, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.GroundSurvey }, What = "Levee engineering",
                Planned = "No consumer: the flood choice (Lowland levee or Move to higher ground) is open on the Planet Map without research; gating it needs Brian's OK." },
            new() { Id = MainGameResearchId.HabitatRelocation, Name = "Habitat Relocation", Tier = MainGameTechTier.Engineering, Points = 10, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.Levees }, What = "Move key buildings and crew to higher ground",
                Planned = "No consumer: Move to higher ground is a Planet Map project open without research; gating it needs Brian's OK." },
            // Brian 2026-12-17 (t821u): environmental terraforming tech gated behind Science Lab research.
            new() { Id = MainGameResearchId.GreenhouseGasFactories, Name = "Greenhouse Gas Factories", Tier = MainGameTechTier.Terraforming, Points = 8, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.SabatierFuel },
                Unlocks = new[] { MainGameBuildingId.GhgFactory },
                What = "Greenhouse-Gas Factory building (+6°C each, max 5) and Polar CO2 release project" },
            new() { Id = MainGameResearchId.NanorodAerosols, Name = "Graphene Aerosols", Tier = MainGameTechTier.Terraforming, Points = 10, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.GreenhouseGasFactories },
                What = "Graphene disk loft project (+30°C to the planet's warming target): electrolysis of CO2 from Martian air, blocking some UV and releasing a little oxygen" },
            new() { Id = MainGameResearchId.OrbitalEngineering, Name = "Orbital Engineering", Tier = MainGameTechTier.Terraforming, Points = 12, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.GreenhouseGasFactories },
                What = "Orbital mirror (+5°C), Comet / ammonia import (+air +water), and L1 Magnetic shield projects" },
            new() { Id = MainGameResearchId.AtmosphericProcessor88, Name = "8.8 m Atmospheric Processor", Tier = MainGameTechTier.Terraforming, Points = 12, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.GreenhouseGasFactories }, What = "Bigger air processor",
                Planned = "No such building yet; it needs its own building and a planet-air effect." },
            new() { Id = MainGameResearchId.SoilTreatment, Name = "Soil Perchlorate Treatment", Tier = MainGameTechTier.Terraforming, Points = 8, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.GreenhouseGasFactories },
                What = "Soil perchlorate treatment works at each camp (cleans toxic perchlorates so plants can spread)" },
            new() { Id = MainGameResearchId.MicrobeSeeding, Name = "Microbe Seeding", Tier = MainGameTechTier.Terraforming, Points = 8, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.ScienceLab },
                What = "Seed microbes and Seed lichen projects (start building breathable oxygen)" },
            new() { Id = MainGameResearchId.OutdoorCrops, Name = "Outdoor Crops", Tier = MainGameTechTier.Terraforming, Points = 10, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.MicrobeSeeding },
                What = "Seed plants project (outdoor plant cover and faster oxygen rise)" },
            new() { Id = MainGameResearchId.RadiationTriage, Name = "Radiation Triage & Field Medbay", Tier = MainGameTechTier.Colony, Points = 6, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.ScienceLab },
                What = "Cuts sickness duration 35%, slows cosmic-ray dose 40%, reduces outbreak spread" },
            new() { Id = MainGameResearchId.AutomatedTraumaClinics, Name = "Automated Trauma Clinics", Tier = MainGameTechTier.Colony, Points = 10, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.RadiationTriage },
                What = "Cuts sickness duration 60%, slows cosmic-ray dose 70%, auto-recovers sick crew in clinics" },
            new() { Id = MainGameResearchId.GeneNanomedicine, Name = "Gene & Nanomedicine", Tier = MainGameTechTier.Colony, Points = 14, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.AutomatedTraumaClinics },
                What = "Prevents major colony outbreaks, 90% radiation & disaster resilience, rapid auto-heal" },
            new() { Id = MainGameResearchId.MarsBornTraining, Name = "Mars-Born Training", Tier = MainGameTechTier.Colony, Points = 10, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.ScienceLab }, What = "Train Mars-born colonists",
                Planned = "No producer: the game has no Mars-born colonists (no births) yet." },
            new() { Id = MainGameResearchId.MedicalBay, Name = "Medical Bay", Tier = MainGameTechTier.Colony, Points = 10, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.ScienceLab }, What = "Medical Bay building",
                Planned = "No consumer: colonists have no injuries or illness to treat yet." },
            new() { Id = MainGameResearchId.SelfSustainingPopulation, Name = "Self-Sustaining Population", Tier = MainGameTechTier.Colony, Points = 16, NeedsLab = true,
                AnyOf = new[] { MainGameResearchId.MarsBornTraining }, What = "Grow the crew on Mars, not from Earth",
                Planned = "Needs Mars-born colonists and crew flights from Earth to replace; neither exists yet." },
        };

        /// <summary>Nodes PK 26 lists that are not built yet (shown as "coming later", not researchable).</summary>
        public static string ComingLater(MainGameTechTier tier) => tier switch
        {
            MainGameTechTier.Isru => "Water from hydrated minerals · Perchlorate oxygen · MOXIE air-to-oxygen",
            MainGameTechTier.Mobility => "Utility rover · Fuel depot",
            MainGameTechTier.Industry => "Foundry selector · Steel frames · Rare-metal refining",
            _ => ""
        };

        public static string TierName(MainGameTechTier tier) => tier switch
        {
            MainGameTechTier.Survival => "SURVIVAL",
            MainGameTechTier.Isru => "ISRU (LIVING OFF MARS)",
            MainGameTechTier.Mobility => "MOBILITY",
            MainGameTechTier.Industry => "INDUSTRY",
            MainGameTechTier.Fabrication => "FABRICATION",
            MainGameTechTier.Engineering => "ENGINEERING",
            MainGameTechTier.Terraforming => "TERRAFORMING",
            _ => "COLONY"
        };

        static readonly MainGameTechNode RetiredSolarSails = new() { Id = MainGameResearchId.SolarSails, Name = "Solar Sails", Tier = MainGameTechTier.Terraforming, Points = 10, NeedsLab = true,
            AnyOf = new[] { MainGameResearchId.GreenhouseGasFactories }, What = "Retired", Planned = "Retired in HGW-409 stage 11." };

        public static MainGameTechNode Get(MainGameResearchId id)
        {
            foreach (var n in Nodes) if (n.Id == id) return n;
            return id == MainGameResearchId.SolarSails ? RetiredSolarSails : null;
        }

        /// <summary>The node that unlocks <paramref name="b"/>, or None.</summary>
        public static MainGameResearchId NodeFor(MainGameBuildingId b)
        {
            foreach (var n in Nodes)
                foreach (var u in n.Unlocks) if (u == b) return n.Id;
            return MainGameResearchId.None;
        }
    }

    /// <summary>
    /// Science Lab tech tiers by Mars Age (Brian 2026-12-25: "Yes, add science lab tech tiers.").
    /// Each node needs CurrentEra >= RequiredAge. Audited against the hard Age gates (MainGameCivilization.EraGateMet):
    /// Age II needs a 2nd founded camp, which needs Sabatier Fuel + the Pressurized Rover, so those stay Age I.
    /// Age IV needs outdoor plants (Seed Plants = Outdoor Crops, after Microbe Seeding), so both stay Age III or earlier.
    /// Every prerequisite is in the same Age or an earlier one (AnyOf: at least the earliest option).
    /// Planned nodes (not researchable yet) carry an Age only for display.
    /// </summary>
    public static class MainGameTechAge
    {
        public static MarsEra RequiredAge(MainGameResearchId id) => id switch
        {
            // Age II · Industrial Outposts
            MainGameResearchId.Hopper => MarsEra.FrontierLanding, // Brian 2026-12-30: Hopper researchable in Age I (faster polar upgrade)
            MainGameResearchId.SinteredRoads => MarsEra.IndustrialOutposts,
            MainGameResearchId.ColonyReactor => MarsEra.IndustrialOutposts,
            MainGameResearchId.PrintedParts => MarsEra.IndustrialOutposts,
            MainGameResearchId.GroundSurvey => MarsEra.IndustrialOutposts,
            MainGameResearchId.WaterRecycling => MarsEra.IndustrialOutposts,
            MainGameResearchId.AutomatedTraumaClinics => MarsEra.IndustrialOutposts,
            // Age III · Atmospheric Dawn
            MainGameResearchId.GeneNanomedicine => MarsEra.AtmosphericDawn,
            MainGameResearchId.MarsRail => MarsEra.AtmosphericDawn,
            // HGW-409 stage 11 (Brian 2026-12-29): warming and seeding both open in Age I.
            MainGameResearchId.NanorodAerosols => MainGameRealisticPlanetData.Enabled ? MarsEra.FrontierLanding : MarsEra.AtmosphericDawn,
            MainGameResearchId.OrbitalEngineering => MarsEra.AtmosphericDawn,
            MainGameResearchId.SoilTreatment => MarsEra.AtmosphericDawn,
            MainGameResearchId.MicrobeSeeding => MainGameRealisticPlanetData.Enabled ? MarsEra.FrontierLanding : MarsEra.AtmosphericDawn,
            MainGameResearchId.OutdoorCrops => MarsEra.AtmosphericDawn,
            MainGameResearchId.LocalElectronics => MarsEra.AtmosphericDawn,
            MainGameResearchId.LocalMedicine => MarsEra.AtmosphericDawn,
            MainGameResearchId.PiledFoundations => MarsEra.AtmosphericDawn,
            MainGameResearchId.SteelAndGlass => MarsEra.AtmosphericDawn,
            MainGameResearchId.AlgaeFood => MarsEra.AtmosphericDawn,
            MainGameResearchId.MachineShop => MarsEra.AtmosphericDawn,
            MainGameResearchId.Levees => MarsEra.AtmosphericDawn,
            MainGameResearchId.MedicalBay => MarsEra.AtmosphericDawn,
            // Age IV · Green Frontier
            MainGameResearchId.AtmosphericProcessor88 => MarsEra.GreenFrontier,
            MainGameResearchId.TrackedVehicles => MarsEra.GreenFrontier,
            MainGameResearchId.HabitatRelocation => MarsEra.GreenFrontier,
            MainGameResearchId.LocalSolarPanels => MarsEra.GreenFrontier,
            MainGameResearchId.MarsBornTraining => MarsEra.GreenFrontier,
            // Age V · Living World
            MainGameResearchId.SelfSustainingPopulation => MarsEra.LivingWorld,
            // Age I · Frontier Landing: Science Lab, Faster Build, Longer Power Reach, Extra Scan Type, Extended Survey,
            // Orbital Scan, Regolith Processing, Sabatier Fuel, Iron from Regolith, Autonomous Flatbed, Small Nuclear Reactor,
            // Pressurized Rover.
            _ => MarsEra.FrontierLanding
        };

        public static string Badge(MarsEra era) => "AGE " + MainGameEraData.EraRoman(era).Substring(4);

        public static string AgeTitle(MarsEra era) => era switch
        {
            MarsEra.IndustrialOutposts => "Age II · Industrial Outposts",
            MarsEra.AtmosphericDawn => "Age III · Atmospheric Dawn",
            MarsEra.GreenFrontier => "Age IV · Green Frontier",
            MarsEra.LivingWorld => "Age V · Living World",
            _ => "Age I · Frontier Landing"
        };

        public static string RequiresText(MarsEra era) => "Requires " + AgeTitle(era);

        /// <summary>Lowest and highest RequiredAge among a branch's nodes, for the branch header.</summary>
        public static string TierAgeBadge(MainGameTechTier tier)
        {
            int lo = 9, hi = -1;
            foreach (var n in MainGameTechTree.Nodes)
            {
                if (n.Tier != tier) continue;
                int a = (int)RequiredAge(n.Id);
                if (a < lo) lo = a;
                if (a > hi) hi = a;
            }
            if (hi < 0) return "";
            return lo == hi ? Badge((MarsEra)lo) : Badge((MarsEra)lo) + "–" + Badge((MarsEra)hi);
        }
    }

    public class MainGameResearch
    {
        readonly HashSet<MainGameResearchId> unlocked = new();
        public MainGameResearchId Active { get; private set; }
        /// <summary>Research points still needed on <see cref="Active"/> (PK 26). Equals shifts with only the field bench.</summary>
        public int WeeksRemaining { get; private set; }
        /// <summary>Colony-side gate (lab built, prologue finished). Returns a reason, or null when the node may start.</summary>
        public System.Func<MainGameResearchId, string> Gate;
        /// <summary>Brian 2026-12-16 (t690u): true when a finished Science Lab exists. A built lab satisfies AnyOf ScienceLab
        /// even when the (now research-free) Science Lab node was never researched.</summary>
        public System.Func<bool> LabBuilt;
        /// <summary>Current Mars Age (wired by the colony). Null = Age I.</summary>
        public System.Func<MarsEra> CurrentAge;
        public MarsEra AgeNow => CurrentAge != null ? CurrentAge() : MarsEra.FrontierLanding;

        /// <summary>Age lock reason for <paramref name="id"/>, or null when the colony's Age allows it. Never applies to finished research.</summary>
        public string AgeLockReason(MainGameResearchId id)
        {
            if (unlocked.Contains(id)) return null;
            var need = MainGameTechAge.RequiredAge(id);
            return AgeNow >= need ? null : MainGameTechAge.RequiresText(need);
        }
        bool PrereqDone(MainGameResearchId p) =>
            unlocked.Contains(p) || (p == MainGameResearchId.ScienceLab && LabBuilt != null && LabBuilt());
        readonly List<MainGameResearchId> justCompleted = new();

        public bool IsTierUnlocked(MainGameResearchTier tier) =>
            tier == MainGameResearchTier.Tier1 ||
            (tier == MainGameResearchTier.Tier2 && unlocked.Count > 0);

        public bool IsUnlocked(MainGameResearchId id) =>
            id == MainGameResearchId.None || unlocked.Contains(id);

        /// <summary>True when at least one Tier-2 research id is still locked (hand seating).</summary>
        public bool HasLockedProject()
        {
            foreach (var n in MainGameTechTree.Nodes)
                if (!unlocked.Contains(n.Id) && WhyCannotBegin(n.Id, ignoreActive: true) == null) return true;
            return false;
        }

        /// <summary>Why <paramref name="id"/> cannot start now, or null (PK 26 prerequisites and lab gate).</summary>
        public string WhyCannotBegin(MainGameResearchId id, bool ignoreActive = false)
        {
            var node = MainGameTechTree.Get(id);
            if (node == null) return "No project";
            if (unlocked.Contains(id)) return "Already unlocked";
            if (node.IsPlanned) return "Not in the game yet";
            string ageLock = AgeLockReason(id);
            if (ageLock != null) return ageLock;
            if (!ignoreActive && Active != MainGameResearchId.None) return "Research already underway";
            if (node.AnyOf.Length > 0)
            {
                bool any = false;
                foreach (var p in node.AnyOf) if (PrereqDone(p)) { any = true; break; }
                if (!any)
                {
                    var names = new List<string>();
                    foreach (var p in node.AnyOf) names.Add(DisplayName(p));
                    return "Needs " + string.Join(" or ", names) + " first";
                }
            }
            return Gate?.Invoke(id);
        }

        /// <summary>Mark a node done without research (old saves, PK 26 migration).</summary>
        public void Grant(MainGameResearchId id)
        {
            if (id == MainGameResearchId.None) return;
            unlocked.Add(id);
            if (Active == id) { Active = MainGameResearchId.None; WeeksRemaining = 0; }
        }

        /// <summary>Nodes finished since the last call (the colony turns them into cards).</summary>
        public List<MainGameResearchId> TakeCompleted()
        {
            var l = new List<MainGameResearchId>(justCompleted);
            justCompleted.Clear();
            return l;
        }

        static string PrereqText(MainGameTechNode n)
        {
            if (n.AnyOf.Length == 0) return "none";
            var names = new List<string>();
            foreach (var p in n.AnyOf) names.Add(DisplayName(p));
            return string.Join(" or ", names);
        }

        /// <summary>One readable line for the research screen. state: 0 done, 1 running, 2 can start, 3 locked, 4 planned (not in the game yet).</summary>
        public string NodeLine(MainGameResearchId id, out int state)
        {
            var n = MainGameTechTree.Get(id);
            string name = DisplayName(id);
            int pts = PointsFor(id);
            string badge = $"<color=#8FC4FF>[{MainGameTechAge.Badge(MainGameTechAge.RequiredAge(id))}]</color> ";
            string unlocks = "";
            if (n != null && n.Unlocks.Length > 0)
            {
                var names = new List<string>();
                foreach (var b in n.Unlocks) names.Add(MainGameData.Get(b).DisplayName);
                unlocks = "  >  " + string.Join(" + ", names);
            }
            else if (n != null) unlocks = "  >  " + n.What;
            if (unlocked.Contains(id) || (id == MainGameResearchId.ScienceLab && PrereqDone(id))) { state = 0; return badge + $"DONE  {name}{unlocks}"; }
            if (id == MainGameResearchId.ScienceLab)
            {
                // Brian 2026-12-16 (t690u): the lab is built from the hand, never researched.
                state = 3;
                return badge + $"NO RESEARCH NEEDED  {name}{unlocks} · {Gate?.Invoke(id) ?? "build it from your hand"}";
            }
            if (n != null && n.IsPlanned)
            {
                state = 4;
                return badge + $"PLANNED  {name} — {pts} pts · after {PrereqText(n)}  >  {n.What} (not in the game yet)";
            }
            if (Active == id)
            {
                state = 1;
                return badge + $"RUNNING  {name} — {pts - WeeksRemaining}/{pts} pts{unlocks}";
            }
            string ageWhy = AgeLockReason(id);
            if (ageWhy != null)
            {
                state = 5;
                return badge + $"AGE LOCKED  {name} — {pts} pts · {ageWhy}{unlocks}";
            }
            string why = WhyCannotBegin(id, ignoreActive: true);
            if (why == null)
            {
                state = Active == MainGameResearchId.None ? 2 : 3;
                return badge + $"{name} — {pts} pts{unlocks}";
            }
            state = 3;
            return badge + $"LOCKED  {name} — {pts} pts · {why}{unlocks}";
        }

        public static int PointsFor(MainGameResearchId id) => MainGameTechTree.Get(id)?.Points ?? MainGameData.ResearchWeeks(id);

        public bool TryBegin(MainGameResearchId id, out string reason)
        {
            reason = null;
            if (id == MainGameResearchId.None) { reason = "No project"; return false; }
            reason = WhyCannotBegin(id);
            if (reason != null) return false;
            Active = id;
            WeeksRemaining = PointsFor(id);
            LabHours = 0f;
            curiosityProgress = 0;
            return true;
        }

        /// <summary>Pause / HUD label for a research id.</summary>
        public static string DisplayName(MainGameResearchId id) => MainGameTechTree.Get(id)?.Name ?? id switch
        {
            MainGameResearchId.FasterBuild => "Faster Build",
            MainGameResearchId.LongerPowerReach => "Longer Power Reach",
            MainGameResearchId.ExtraScanType => "Extra Scan Type",
            MainGameResearchId.ExtendedSurvey => "Extended Survey",
            _ => id.ToString()
        };

        int curiosityProgress;

        /// <summary>
        /// Item 13 Curiosity bonus (percent). Each 100% takes one shift off the active project,
        /// but never the last shift, so completion still happens in <see cref="TickWeek"/>.
        /// </summary>
        public void AddCuriosityProgress(int percent)
        {
            if (Active == MainGameResearchId.None || percent <= 0) return;
            curiosityProgress += percent;
            while (curiosityProgress >= 100 && WeeksRemaining > 1)
            {
                curiosityProgress -= 100;
                WeeksRemaining--;
            }
        }

        public void TickWeek(List<string> log) => TickWeek(log, 1);

        /// <summary>Part C: lab-hours worked toward the next research point.</summary>
        public float LabHours { get; private set; }

        /// <summary>
        /// Part C (2026-12-11): staffed Scientists add lab-hours (one each per work hour); every
        /// <see cref="MainGameData.LabHoursPerResearchPoint"/> (16) lab-hours is one research point.
        /// </summary>
        public void AddLabHours(float hours, List<string> log)
        {
            if (Active == MainGameResearchId.None || WeeksRemaining <= 0 || hours <= 0f) return;
            LabHours += hours;
            while (LabHours + 1e-4f >= MainGameData.LabHoursPerResearchPoint && Active != MainGameResearchId.None)
            {
                LabHours -= MainGameData.LabHoursPerResearchPoint;
                TickWeek(log, 1);
            }
            if (Active == MainGameResearchId.None) LabHours = 0f;
        }

        /// <summary>PK 26: spend this shift's research points on the active node.</summary>
        public void TickWeek(List<string> log, int points)
        {
            if (Active == MainGameResearchId.None || WeeksRemaining <= 0) return;
            WeeksRemaining = System.Math.Max(0, WeeksRemaining - System.Math.Max(1, points));
            if (WeeksRemaining > 0) return;
            unlocked.Add(Active);
            justCompleted.Add(Active);
            log?.Add($"Research complete: {DisplayName(Active)}");
            Active = MainGameResearchId.None;
        }

        /// <summary>Save (PK item 16).</summary>
        internal void CaptureInto(MainGameColonySnapshot s)
        {
            s.researchUnlocked.Clear();
            foreach (var id in unlocked) s.researchUnlocked.Add((int)id);
            s.researchActive = (int)Active;
            s.researchWeeksRemaining = WeeksRemaining;
            s.researchCuriosityProgress = curiosityProgress;
            s.researchLabHours = LabHours;
        }

        /// <summary>Load (PK item 16).</summary>
        internal void RestoreFrom(MainGameColonySnapshot s)
        {
            unlocked.Clear();
            foreach (int id in s.researchUnlocked) unlocked.Add((MainGameResearchId)id);
            Active = (MainGameResearchId)s.researchActive;
            WeeksRemaining = s.researchWeeksRemaining;
            curiosityProgress = s.researchCuriosityProgress;
            LabHours = System.Math.Max(0f, s.researchLabHours);
        }

        /// <summary>
        /// Part C (2026-12-11): the colony-day penalty for Survey Team hexes over the card budget is gone (always 0).
        /// The trail is limited by <see cref="EvaSuitHours"/> instead. Kept for the survey paint code that reads it.
        /// </summary>
        public float SurveyOverageDaysPerHex() => 0f;

        /// <summary>Part C: suit-hours the Survey Team carries per sortie (Extended Survey: +25%).</summary>
        public float EvaSuitHours() =>
            MainGameData.SurveyEvaSuitHours * (IsUnlocked(MainGameResearchId.ExtendedSurvey) ? 1.25f : 1f);
    }

    public sealed partial class MainGameColony
    {
        /// <summary>HGW-421: Current unlocked Medical Tech tier (0 = none, 1 = Radiation Triage, 2 = Automated Trauma Clinics, 3 = Gene & Nanomedicine).</summary>
        public int MedicalTechTier()
        {
            if (Research == null) return 0;
            if (Research.IsUnlocked(MainGameResearchId.GeneNanomedicine)) return 3;
            if (Research.IsUnlocked(MainGameResearchId.AutomatedTraumaClinics)) return 2;
            if (Research.IsUnlocked(MainGameResearchId.RadiationTriage)) return 1;
            return 0;
        }

        /// <summary>Multiplier on newly assigned sickness duration (1.0 -> 0.65 -> 0.40 -> 0.20).</summary>
        public float MedicalSicknessDurationMultiplier() => MedicalTechTier() switch
        {
            3 => 0.20f,
            2 => 0.40f,
            1 => 0.65f,
            _ => 1.00f
        };

        /// <summary>Multiplier on cosmic-ray dose accumulation rate (1.0 -> 0.60 -> 0.30 -> 0.10).</summary>
        public float MedicalCosmicDoseMultiplier() => MedicalTechTier() switch
        {
            3 => 0.10f,
            2 => 0.30f,
            1 => 0.60f,
            _ => 1.00f
        };

        /// <summary>True once Gene & Nanomedicine is unlocked — prevents major colony-wide outbreaks.</summary>
        public bool MedicalPreventsMajorOutbreaks => MedicalTechTier() >= 3;

        /// <summary>Applies Medical Tech sickness duration reduction (always at least 1 cycle).</summary>
        public int ApplyMedicalSicknessDuration(int baseCycles) =>
            System.Math.Max(1, (int)System.Math.Ceiling(System.Math.Max(1, baseCycles) * MedicalSicknessDurationMultiplier()));

        /// <summary>Extra automatic clinic recovery cycles per tick from Tier 2/3 Medical Tech.</summary>
        public int MedicalAutoHealBonusCycles() => MedicalTechTier() switch
        {
            3 => 2,
            2 => 1,
            _ => 0
        };

        /// <summary>Short player-facing summary of current medical tech resilience.</summary>
        public string MedicalTechSummaryLine() => MedicalTechTier() switch
        {
            3 => "Medical Tech III (Gene & Nanomedicine): 90% radiation resilience, outbreak immunity, rapid auto-heal",
            2 => "Medical Tech II (Automated Trauma Clinics): -70% cosmic dose, -60% sickness duration, clinic auto-recovery",
            1 => "Medical Tech I (Radiation Triage & Field Medbay): -40% cosmic dose, -35% sickness duration",
            _ => "Medical Tech: Base lander medkit (research Radiation Triage in Science Lab to slow cosmic sickness)"
        };
    }
}
