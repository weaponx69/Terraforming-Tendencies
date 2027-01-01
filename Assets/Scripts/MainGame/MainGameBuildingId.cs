namespace GameDevTV.RTS.MainGame
{
    public enum MainGameBuildingId
    {
        None = 0,
        Aquifer,
        Oxygen,
        Solar,
        Habitat,
        WindTurbine,
        CommandPost, // landing pad, pre-placed
        Greenhouse, // Solar Greenhouse: rations (colonist needs)
        Commons, // Urban Green Commons: day-off seats (colonist needs)
        RegolithProcessor, // PK 25 (a): Materials from iron-rich regolith on any hex. Appended: saves store the int.
        Co2Collector, // PK 25 (b): CO2 from the thin air on any hex (Mars has no gas wells). Appended.
        ScienceLab, // PK 26: research points from a Scientist on shift. Appended.
        SabatierPlant, // PK 26: CO2 + ice to methane and oxygen fuel. Appended.
        SmallReactor, // PK 26: storm-proof Small Nuclear Reactor. Appended. PK 32 (b): reactor tier 2.
        Kilopower, // PK 32 (b): tier 1 Kilopower Unit from the landing cargo hold. Appended.
        ColonyReactor, // PK 32 (b): tier 3 Colony Reactor (research after Keep Playing). Appended.
        PowerCable, // PK 32 (b): conduct-only cable that links a far-sited reactor. Appended.
        GhgFactory, // Brian 2026-12-17 (t821u): placeable Greenhouse-Gas Factory (+6C warming target each, max 5). Appended.
        WasteRecycler, // PK item 67: dedicated Waste Recycler (non-Habitat waste processing). Appended: saves store the int.
        ModerateHeater, // M85 (C1/D1): placeable Moderate Heater (+3C warming target when powered, tier-2 via Upgrade screen). Appended.
        WaterPump, // M86 (D1): placeable Water Pump (moves melt into PlanetWater faster when staffed & powered). Appended.
        OutdoorFarm, // HGW-340: open-air Outdoor Farm (high food yield, 0 kW, unlocks once outdoor plants & clean soil & liquid water are viable). Appended.
        Hydroponics, // HGW-423: standalone pressurized Hydroponics building available at every camp (including polar). Appended.
        QrfStation, // HGW-425: QRF Station (fire-station base for QRF emergency-response teams), buildable at every camp. Appended.
        Foundry // HGW-431: Age II outdoor local 3D-printing Foundry (iron, steel, carbon composites), buildable at every camp. Appended.
    }
}
