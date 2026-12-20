using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>PR B (Item 74 / M79): supply bundles an outpost Command Post can pull from another camp.</summary>
    public enum MainGameSupplyKind
    {
        Rations = 0,
        Materials = 1,
        Water = 2,
        Fuel = 3
    }

    /// <summary>PR B (Item 74 / M79): an in-transit supply convoy between two founded camps.</summary>
    public sealed class MainGameSupplyConvoy
    {
        public int FromCamp;
        public int ToCamp;
        public MainGameSupplyKind Kind;
        public int Amount;
        public int SecondaryAmount;
        public MainGameVehicle Vehicle;
        public bool ByRail;
        public bool Emergency;
        /// <summary>Legacy shift counters kept only so older saves round-trip; timing now uses TravelDays / DaysLeft.</summary>
        public int ShiftsLeft;
        public int TotalShifts;
        /// <summary>Continuous real time: total travel time in game days (distance / vehicle speed).</summary>
        public float TravelDays;
        /// <summary>Game days still to go; counts down continuously with the colony clock.</summary>
        public float DaysLeft;
        double lastClockSeconds = double.NaN;
        internal double LastClockSeconds { get => lastClockSeconds; set => lastClockSeconds = value; }

        public string TransportName => ByRail
            ? "Mars Rail / Maglev"
            : Emergency ? "emergency electric flatbed"
            : MainGameColony.VehicleName(Vehicle);

        public string CargoSummary => Kind switch
        {
            MainGameSupplyKind.Rations => $"{Amount} rations",
            MainGameSupplyKind.Materials => $"{Amount} Materials",
            MainGameSupplyKind.Water => $"{Amount} water",
            MainGameSupplyKind.Fuel => $"{Amount} methane + {SecondaryAmount} oxygen",
            _ => $"{Amount} supplies"
        };
    }

    /// <summary>
    /// Fix #8 (Brian 2026-12-19): one colonist travelling from Home Base to an existing outpost by role request.
    /// Travels in continuous real time (game days = route distance / vehicle speed), like supply convoys.
    /// </summary>
    public sealed class MainGameCrewTransfer
    {
        public int ToCamp;
        /// <summary>Requested role (ColonistTrait.None = any idle colonist).</summary>
        public ColonistTrait Role;
        public MainGameVehicle Vehicle;
        public bool ByRail;
        /// <summary>Fuel-free emergency electric flatbed crew trip (Brian approved 2026-12-20).</summary>
        public bool Emergency;
        public MainGameColonistSave Colonist;
        public float TravelDays;
        public float DaysLeft;
        double lastClockSeconds = double.NaN;
        internal double LastClockSeconds { get => lastClockSeconds; set => lastClockSeconds = value; }

        public string TransportName => ByRail ? "Mars Rail / Maglev"
            : Emergency ? "emergency electric flatbed"
            : MainGameColony.VehicleName(Vehicle);
        public string Who => Colonist != null && !string.IsNullOrEmpty(Colonist.name) ? Colonist.name : "A colonist";
    }

    /// <summary>
    /// PR B — Light Expand: Transportation & Outpost Supply System (Item 74, M79).
    /// Covers:
    ///   1) 4-tier inter-camp transport ladder (Autonomous Flatbed -> Pressurized Rover -> Hopper -> Mars Rail / Maglev),
    ///   2) Mars Rail / Maglev links (zero-methane high-capacity electric convoys (2 h)),
    ///   3) Command Post "Request Supplies" (M79) pulling from Home Base or any donor camp with surplus,
    ///   4) Never-stranded emergency electric flatbed safeguard + upfront Outpost Starter Checklist.
    /// Starting balance numbers are marked as proposals for Brian's sign-off.
    /// </summary>
    public sealed partial class MainGameColony
    {
        readonly List<(int a, int b)> railLinks = new();
        readonly List<MainGameSupplyConvoy> activeConvoys = new();

        public IReadOnlyList<(int a, int b)> RailLinks => railLinks;
        public int RailLinkCount => railLinks.Count;
        public IReadOnlyList<MainGameSupplyConvoy> ActiveConvoys => activeConvoys;

        // Continuous real-time convoy travel (Brian 2026-12-19: "measured in days and speed", "based on real time
        // not in chunks of time"). travelDays = route distance on the Planet Map / vehicle speed. Starting values.
        /// <summary>Tier 1 Autonomous Cargo Flatbed Rover: map units per game day.</summary>
        public const float FlatbedSpeedPerDay = 70f;
        /// <summary>Never-stranded Emergency Electric Flatbed Drop: a little slower than a built Flatbed.</summary>
        public const float EmergencyFlatbedSpeedPerDay = 50f;
        /// <summary>Tier 2 Pressurized Rover.</summary>
        public const float PressurizedRoverSpeedPerDay = 110f;
        /// <summary>Tier 3 Hopper (suborbital).</summary>
        public const float HopperSpeedPerDay = 360f;
        /// <summary>Tier 4 Mars Rail / Maglev: 2 game hours on every link.</summary>
        public const float RailTravelDays = 2f / 24f;
        /// <summary>Sintered Roads and Pads: ground convoys (flatbed, emergency flatbed, rover) go 25% faster.</summary>
        public const float RoadSpeedBonus = 1.25f;

        /// <summary>Distance between two sectors on the Planet Map (map units).</summary>
        public static float RouteDistance(int a, int b)
        {
            var s = MainGamePlanetData.Sectors;
            if (a < 0 || b < 0 || a >= s.Length || b >= s.Length) return 0f;
            return Vector2.Distance(s[a].MapPos, s[b].MapPos);
        }

        /// <summary>Travel time in game days = route distance / vehicle speed (rail: fixed 2 h).</summary>
        public float SupplyTravelDays(int fromCamp, int toCamp, MainGameVehicle vehicle, bool byRail, bool emergency)
        {
            if (byRail) return RailTravelDays;
            float speed = emergency ? EmergencyFlatbedSpeedPerDay : vehicle switch
            {
                MainGameVehicle.Hopper => HopperSpeedPerDay,
                MainGameVehicle.PressurizedRover => PressurizedRoverSpeedPerDay,
                _ => FlatbedSpeedPerDay
            };
            bool ground = emergency || vehicle != MainGameVehicle.Hopper;
            if (ground && HasRoads) speed *= RoadSpeedBonus;
            return Math.Max(1f / 24f, RouteDistance(fromCamp, toCamp) / speed);
        }

        /// <summary>"1 h", "12 h", "1.5 days" for a span of game days still to go.</summary>
        public static string ConvoyTimeText(double days)
        {
            if (days <= 0) return "arrived";
            if (days < 1.0) return $"{Math.Max(1, Math.Ceiling(days * 24.0 - 1e-6)):0} h";
            return days < 10 ? $"{days:0.#} days" : $"{Math.Round(days):0} days";
        }

        static double ClockSeconds()
        {
            var tl = MainGameTimeLapse.Instance;
            return tl != null ? tl.AbsoluteGameSeconds : double.NaN;
        }

        /// <summary>0 at departure, 1 on arrival (for the Planet Map convoy dot).</summary>
        public static float ConvoyProgress(MainGameSupplyConvoy cv)
        {
            if (cv == null || cv.TravelDays <= 0f) return 1f;
            return Mathf.Clamp01(1f - cv.DaysLeft / cv.TravelDays);
        }

        /// <summary>Minimum rations left behind at a donor camp so requesting supplies never starves Home Base.</summary>
        const int DonorRationsReserve = 21;

        static (int a, int b) NormalizePair(int x, int y) => x < y ? (x, y) : (y, x);

        public bool HasRailLink(int campA, int campB)
        {
            if (campA == campB || campA < 0 || campB < 0) return false;
            var p = NormalizePair(campA, campB);
            foreach (var l in railLinks)
                if (l.a == p.a && l.b == p.b) return true;
            return false;
        }

        public string WhyCannotBuildRailLink(int targetCamp)
        {
            if (!TerraformChapterActive) return "Finish the prologue contract first.";
            if (targetCamp < 0 || targetCamp >= planetSectors.Count) return "No such sector.";
            if (targetCamp == ActiveCampIndex) return "Pick another founded camp to link.";
            if (!planetSectors[ActiveCampIndex].Founded || !planetSectors[targetCamp].Founded)
                return "Both camps must be founded first.";
            if (HasRailLink(ActiveCampIndex, targetCamp))
                return "Mars Rail / Maglev already links these camps.";
            if (Research == null || !Research.IsUnlocked(MainGameResearchId.MarsRail))
                return "Research Mars Rail / Maglev Line first (Mobility tree, 14 pts, after Hopper or Sintered Roads).";
            int haveIron = GetStock(MainGameResourceId.Iron);
            int haveMats = GetStock(MainGameResourceId.Minerals);
            if (haveIron < MainGameMobilityData.RailIronCost || haveMats < MainGameMobilityData.RailMaterialsCost)
                return $"Mars Rail needs {MainGameMobilityData.RailIronCost} iron + {MainGameMobilityData.RailMaterialsCost} Materials (you have {haveIron} + {haveMats}).";
            return "";
        }

        public bool TryBuildRailLink(int targetCamp, List<string> log = null)
        {
            string why = WhyCannotBuildRailLink(targetCamp);
            if (why.Length > 0) { LastPlanetNote = why; log?.Add(why); return false; }
            TrySpendStock(MainGameResourceId.Iron, MainGameMobilityData.RailIronCost);
            TrySpendStock(MainGameResourceId.Minerals, MainGameMobilityData.RailMaterialsCost);
            railLinks.Add(NormalizePair(ActiveCampIndex, targetCamp));
            string aName = planetSectors[ActiveCampIndex].Def.Name;
            string bName = planetSectors[targetCamp].Def.Name;
            LastPlanetNote = $"Mars Rail / Maglev Line completed between {aName} and {bName} ({MainGameMobilityData.RailIronCost} iron, {MainGameMobilityData.RailMaterialsCost} Materials). Convoys between them are now zero-methane electric runs that take 2 h.";
            log?.Add(LastPlanetNote);
            return true;
        }

        /// <summary>Starting payload sizes per transport tier (starting values for Brian's review).</summary>
        public static void SupplyBundleAmount(MainGameSupplyKind kind, MainGameVehicle vehicle, bool byRail, bool emergency,
            out int primary, out int secondary)
        {
            secondary = 0;
            if (byRail)
            {
                switch (kind)
                {
                    case MainGameSupplyKind.Rations: primary = 168; return;
                    case MainGameSupplyKind.Materials: primary = 60; return;
                    case MainGameSupplyKind.Water: primary = 60; return;
                    case MainGameSupplyKind.Fuel: primary = 30; secondary = 60; return;
                }
            }
            if (emergency)
            {
                switch (kind)
                {
                    case MainGameSupplyKind.Rations: primary = 28; return;
                    case MainGameSupplyKind.Materials: primary = 12; return;
                    case MainGameSupplyKind.Water: primary = 10; return;
                    case MainGameSupplyKind.Fuel: primary = 6; secondary = 12; return;
                }
            }
            switch (vehicle)
            {
                case MainGameVehicle.Hopper:
                    switch (kind)
                    {
                        case MainGameSupplyKind.Rations: primary = 126; return;
                        case MainGameSupplyKind.Materials: primary = 40; return;
                        case MainGameSupplyKind.Water: primary = 45; return;
                        case MainGameSupplyKind.Fuel: primary = 20; secondary = 40; return;
                    }
                    break;
                case MainGameVehicle.PressurizedRover:
                    switch (kind)
                    {
                        case MainGameSupplyKind.Rations: primary = 84; return;
                        case MainGameSupplyKind.Materials: primary = 24; return;
                        case MainGameSupplyKind.Water: primary = 30; return;
                        case MainGameSupplyKind.Fuel: primary = 12; secondary = 24; return;
                    }
                    break;
                default: // AutonomousFlatbed
                    switch (kind)
                    {
                        case MainGameSupplyKind.Rations: primary = 42; return;
                        case MainGameSupplyKind.Materials: primary = 15; return;
                        case MainGameSupplyKind.Water: primary = 15; return;
                        case MainGameSupplyKind.Fuel: primary = 6; secondary = 12; return;
                    }
                    break;
            }
            primary = 0;
        }

        /// <summary>
        /// Pick the highest-tier available transport for a supply convoy from <paramref name="fromCamp"/> to
        /// <paramref name="toCamp"/>, given the donor camp's available methane/oxidizer fuel.
        /// Never returns unavailable: falls back to electric Flatbed Rover (or Emergency Electric Flatbed Drop)
        /// so an outpost is never stranded even with 0 methane/oxygen.
        /// </summary>
        public void SelectSupplyTransport(int fromCamp, int toCamp, int donorCh4, int donorO2,
            out MainGameVehicle vehicle, out bool byRail, out bool emergency, out int ch4, out int o2)
        {
            byRail = false;
            emergency = false;
            ch4 = 0;
            o2 = 0;

            // Tier 4: Mars Rail / Maglev Line
            if (HasRailLink(fromCamp, toCamp))
            {
                vehicle = MainGameVehicle.None;
                byRail = true;
                return;
            }

            bool polar = (toCamp >= 0 && toCamp < planetSectors.Count && planetSectors[toCamp].Def.Specialty == MainGameSectorSpecialty.PolarIce)
                      || (fromCamp >= 0 && fromCamp < planetSectors.Count && planetSectors[fromCamp].Def.Specialty == MainGameSectorSpecialty.PolarIce);

            // Tier 3: Hopper (fast, high payload, methane-fueled)
            if (HasHopper && HopperRepairShifts == 0)
            {
                int hc = HasRoads ? Halve(MainGameMobilityData.HopperSupplyMethane) : MainGameMobilityData.HopperSupplyMethane;
                int ho = HasRoads ? Halve(MainGameMobilityData.HopperSupplyOxygen) : MainGameMobilityData.HopperSupplyOxygen;
                if (donorCh4 >= hc && donorO2 >= ho)
                {
                    vehicle = MainGameVehicle.Hopper;
                    ch4 = hc; o2 = ho;
                    return;
                }
            }

            // Tier 2: Pressurized Rover (overland non-polar, medium-large payload)
            if (!polar && HasRover && RoverRepairShifts == 0)
            {
                int rc = HasRoads ? Halve(MainGameMobilityData.RoverSupplyMethane) : MainGameMobilityData.RoverSupplyMethane;
                int ro = HasRoads ? Halve(MainGameMobilityData.RoverSupplyOxygen) : MainGameMobilityData.RoverSupplyOxygen;
                if (donorCh4 >= rc && donorO2 >= ro)
                {
                    vehicle = MainGameVehicle.PressurizedRover;
                    ch4 = rc; o2 = ro;
                    return;
                }
            }

            // Tier 1: Autonomous Cargo Flatbed Rover (unmanned, battery-electric, 0 methane/oxygen)
            if (HasFlatbed)
            {
                vehicle = MainGameVehicle.AutonomousFlatbed;
                return;
            }

            // Never-stranded safeguard: Emergency Unmanned Flatbed Drop from Home Base (0 fuel)
            vehicle = MainGameVehicle.AutonomousFlatbed;
            emergency = true;
        }

        static int SnapGetStock(MainGameColonySnapshot c, MainGameResourceId id)
        {
            if (c?.stocks == null) return 0;
            int k = (int)id;
            foreach (var p in c.stocks) if (p.key == k) return p.value;
            return 0;
        }

        static void SnapAddStock(MainGameColonySnapshot c, MainGameResourceId id, int delta)
        {
            if (c == null || delta == 0) return;
            if (c.stocks == null) c.stocks = new List<MainGameIntPair>();
            int k = (int)id;
            foreach (var p in c.stocks)
            {
                if (p.key == k) { p.value = Math.Max(0, p.value + delta); return; }
            }
            if (delta > 0) c.stocks.Add(new MainGameIntPair { key = k, value = delta });
        }

        bool TryInspectDonor(int donorIndex, MainGameSupplyKind kind,
            out MainGameGameSnapshot donorSnap, out MainGameVehicle vehicle, out bool byRail, out bool emergency,
            out int fuelCh4, out int fuelO2, out int amount, out int secondary, out string shortReason)
        {
            donorSnap = null;
            vehicle = MainGameVehicle.AutonomousFlatbed;
            byRail = false;
            emergency = false;
            fuelCh4 = 0; fuelO2 = 0;
            amount = 0; secondary = 0;
            shortReason = "";

            if (donorIndex < 0 || donorIndex >= planetSectors.Count || donorIndex == ActiveCampIndex)
            {
                shortReason = "No donor camp.";
                return false;
            }
            var sec = planetSectors[donorIndex];
            if (!sec.Founded) { shortReason = "Not founded."; return false; }

            if (!string.IsNullOrEmpty(sec.SnapshotJson))
                donorSnap = JsonUtility.FromJson<MainGameGameSnapshot>(sec.SnapshotJson);

            var col = donorSnap?.colony;
            int donorCh4 = col != null ? SnapGetStock(col, MainGameResourceId.Methane) : 0;
            int donorO2 = col != null ? SnapGetStock(col, MainGameResourceId.Oxidizer) : 0;

            SelectSupplyTransport(donorIndex, ActiveCampIndex, donorCh4, donorO2,
                out vehicle, out byRail, out emergency, out fuelCh4, out fuelO2);
            SupplyBundleAmount(kind, vehicle, byRail, emergency, out amount, out secondary);

            switch (kind)
            {
                case MainGameSupplyKind.Rations:
                {
                    int avail = Math.Max(0, sec.Rations - DonorRationsReserve);
                    if (avail < 14)
                    {
                        shortReason = $"{sec.Def.Name} has only {sec.Rations} rations.";
                        return false;
                    }
                    amount = Math.Min(amount, avail);
                    return true;
                }
                case MainGameSupplyKind.Materials:
                {
                    int avail = (col != null ? SnapGetStock(col, MainGameResourceId.Minerals) : 0) + sec.InboxMaterials;
                    if (avail < 4)
                    {
                        shortReason = $"{sec.Def.Name} has {avail} Materials.";
                        return false;
                    }
                    amount = Math.Min(amount, avail);
                    return true;
                }
                case MainGameSupplyKind.Water:
                {
                    int availWater = col != null ? col.water : 0;
                    int availIce = (col != null ? col.iceStock : 0) + sec.InboxIce;
                    int total = availWater + availIce;
                    if (total < 4)
                    {
                        shortReason = $"{sec.Def.Name} has only {total} water/ice.";
                        return false;
                    }
                    amount = Math.Min(amount, total);
                    return true;
                }
                case MainGameSupplyKind.Fuel:
                {
                    int availCh4 = Math.Max(0, donorCh4 - fuelCh4);
                    int availO2 = Math.Max(0, donorO2 - fuelO2);
                    if (availCh4 < 2 || availO2 < 4)
                    {
                        shortReason = $"{sec.Def.Name} has {donorCh4} CH4 + {donorO2} O2.";
                        return false;
                    }
                    amount = Math.Min(amount, availCh4);
                    secondary = Math.Min(secondary, availO2);
                    return true;
                }
                default:
                    shortReason = "Unknown supply kind.";
                    return false;
            }
        }

        /// <summary>
        /// Preview / check whether the current camp can request <paramref name="kind"/> from another founded camp
        /// (prefers Home Base 0 first, then any other founded camp with surplus).
        /// </summary>
        public string WhyCannotRequestSupplies(MainGameSupplyKind kind, out int donorCamp, out string previewLine)
        {
            donorCamp = -1;
            previewLine = "";
            if (!TerraformChapterActive) return "Finish the prologue contract first.";
            if (FoundedCampCount < 2) return "Found another camp first.";

            string lastReason = "No other camp has surplus.";
            // Try Home Base (0) first, then other founded camps.
            var order = new List<int>();
            if (ActiveCampIndex != 0 && planetSectors[0].Founded) order.Add(0);
            for (int i = 0; i < planetSectors.Count; i++)
                if (i != ActiveCampIndex && i != 0 && planetSectors[i].Founded) order.Add(i);

            foreach (int idx in order)
            {
                if (TryInspectDonor(idx, kind, out _, out var v, out bool byRail, out bool emergency,
                    out int fCh4, out int fO2, out int amt, out int secAmt, out string why))
                {
                    donorCamp = idx;
                    string cargo = kind switch
                    {
                        MainGameSupplyKind.Rations => $"+{amt} Rations",
                        MainGameSupplyKind.Materials => $"+{amt} Materials",
                        MainGameSupplyKind.Water => $"+{amt} Water",
                        MainGameSupplyKind.Fuel => $"+{amt} CH4 / +{secAmt} O2",
                        _ => $"+{amt}"
                    };
                    string eta = ConvoyTimeText(SupplyTravelDays(idx, ActiveCampIndex, v, byRail, emergency));
                    string via = byRail ? $"Maglev, {eta}, 0 fuel"
                        : emergency ? $"Emergency Flatbed, {eta}, 0 fuel"
                        : v == MainGameVehicle.AutonomousFlatbed ? $"Flatbed, {eta}, 0 fuel"
                        : $"{(v == MainGameVehicle.Hopper ? "Hopper" : "Rover")}, {eta}, {fCh4} CH4+{fO2} O2";
                    previewLine = $"{cargo} from {planetSectors[idx].Def.Name} ({via})";
                    return "";
                }
                lastReason = why;
            }
            return lastReason;
        }

        /// <summary>
        /// Command Post "Request Supplies" (M79): pull a supply bundle from Home Base (or another camp with surplus)
        /// to the active camp using the best available transport tier (with never-stranded electric flatbed fallback).
        /// </summary>
        public bool TryRequestSupplies(MainGameSupplyKind kind, List<string> log = null)
        {
            string why = WhyCannotRequestSupplies(kind, out int donorIdx, out _);
            if (why.Length > 0 || donorIdx < 0)
            {
                LastPlanetNote = why;
                log?.Add(why);
                return false;
            }

            if (!TryInspectDonor(donorIdx, kind, out var donorSnap, out var v, out bool byRail, out bool emergency,
                out int fCh4, out int fO2, out int amt, out int secAmt, out string fail))
            {
                LastPlanetNote = fail;
                log?.Add(fail);
                return false;
            }

            var sec = planetSectors[donorIdx];
            var col = donorSnap?.colony;

            // Deduct trip fuel from donor camp if using fueled Rover/Hopper.
            if (col != null && (fCh4 > 0 || fO2 > 0))
            {
                SnapAddStock(col, MainGameResourceId.Methane, -fCh4);
                SnapAddStock(col, MainGameResourceId.Oxidizer, -fO2);
                FuelMethaneBurned += fCh4;
                FuelOxygenBurned += fO2;
            }

            // Deduct cargo from donor camp under existing stock rules.
            switch (kind)
            {
                case MainGameSupplyKind.Rations:
                    sec.Rations = Math.Max(0, sec.Rations - amt);
                    if (col != null) col.rations = Math.Max(0, col.rations - amt);
                    break;
                case MainGameSupplyKind.Materials:
                {
                    int fromInbox = Math.Min(sec.InboxMaterials, amt);
                    sec.InboxMaterials -= fromInbox;
                    int rem = amt - fromInbox;
                    if (rem > 0 && col != null) SnapAddStock(col, MainGameResourceId.Minerals, -rem);
                    break;
                }
                case MainGameSupplyKind.Water:
                {
                    int rem = amt;
                    if (col != null && col.water > 0)
                    {
                        int take = Math.Min(col.water, rem);
                        col.water -= take;
                        rem -= take;
                    }
                    if (rem > 0 && sec.InboxIce > 0)
                    {
                        int take = Math.Min(sec.InboxIce, rem);
                        sec.InboxIce -= take;
                        rem -= take;
                    }
                    if (rem > 0 && col != null && col.iceStock > 0)
                    {
                        int take = Math.Min(col.iceStock, rem);
                        col.iceStock -= take;
                    }
                    break;
                }
                case MainGameSupplyKind.Fuel:
                    if (col != null)
                    {
                        SnapAddStock(col, MainGameResourceId.Methane, -amt);
                        SnapAddStock(col, MainGameResourceId.Oxidizer, -secAmt);
                    }
                    break;
            }

            if (donorSnap != null)
                sec.SnapshotJson = JsonUtility.ToJson(donorSnap);

            var convoy = new MainGameSupplyConvoy
            {
                FromCamp = donorIdx,
                ToCamp = ActiveCampIndex,
                Kind = kind,
                Amount = amt,
                SecondaryAmount = secAmt,
                Vehicle = v,
                ByRail = byRail,
                Emergency = emergency,
            };
            convoy.TravelDays = SupplyTravelDays(donorIdx, ActiveCampIndex, v, byRail, emergency);
            convoy.DaysLeft = convoy.TravelDays;
            convoy.LastClockSeconds = ClockSeconds();

            activeConvoys.Add(convoy);
            string fuelNote = (fCh4 > 0 || fO2 > 0) ? $"{fCh4} CH4 + {fO2} O2 fuel" : "0 fuel, electric";
            LastPlanetNote = $"Requested {convoy.CargoSummary} from {sec.Def.Name} by {convoy.TransportName} ({fuelNote}). Arrives in {ConvoyTimeText(convoy.TravelDays)}.";
            log?.Add(LastPlanetNote);
            return true;
        }

        void DeliverConvoy(MainGameSupplyConvoy convoy, List<string> log)
        {
            if (convoy == null || convoy.ToCamp < 0 || convoy.ToCamp >= planetSectors.Count) return;
            var tgt = planetSectors[convoy.ToCamp];
            if (convoy.ToCamp == ActiveCampIndex)
            {
                switch (convoy.Kind)
                {
                    case MainGameSupplyKind.Rations:
                        Rations += convoy.Amount;
                        break;
                    case MainGameSupplyKind.Materials:
                        AddStock(MainGameResourceId.Minerals, convoy.Amount);
                        break;
                    case MainGameSupplyKind.Water:
                        Water += convoy.Amount;
                        break;
                    case MainGameSupplyKind.Fuel:
                        AddStock(MainGameResourceId.Methane, convoy.Amount);
                        AddStock(MainGameResourceId.Oxidizer, convoy.SecondaryAmount);
                        break;
                }
            }
            else
            {
                switch (convoy.Kind)
                {
                    case MainGameSupplyKind.Rations:
                        tgt.Rations += convoy.Amount;
                        break;
                    case MainGameSupplyKind.Materials:
                        tgt.InboxMaterials += convoy.Amount;
                        RecordMinedMaterials(convoy.Amount);
                        break;
                    case MainGameSupplyKind.Water:
                        tgt.InboxIce += convoy.Amount;
                        break;
                    case MainGameSupplyKind.Fuel:
                        if (!string.IsNullOrEmpty(tgt.SnapshotJson))
                        {
                            var snap = JsonUtility.FromJson<MainGameGameSnapshot>(tgt.SnapshotJson);
                            if (snap?.colony != null)
                            {
                                SnapAddStock(snap.colony, MainGameResourceId.Methane, convoy.Amount);
                                SnapAddStock(snap.colony, MainGameResourceId.Oxidizer, convoy.SecondaryAmount);
                                tgt.SnapshotJson = JsonUtility.ToJson(snap);
                            }
                        }
                        break;
                }
            }
            log?.Add($"Supply convoy arrived at {tgt.Def.Name}: +{convoy.CargoSummary} via {convoy.TransportName}.");
        }

        /// <summary>Old weekly lump (unit-test colonies without the real-time clock): move convoys on by 7 days.</summary>
        void TickSupplyConvoys(List<string> log, List<string> parts)
        {
            if (RealtimeClock) { AdvanceSupplyConvoys(); return; }
            for (int i = activeConvoys.Count - 1; i >= 0; i--)
            {
                var cv = activeConvoys[i];
                cv.DaysLeft -= DaysPerOldWeek;
                if (cv.DaysLeft > 1e-5f) continue;
                cv.DaysLeft = 0f;
                activeConvoys.RemoveAt(i);
                DeliverConvoy(cv, log);
                RaiseSupplyArrival(cv);
                parts?.Add($"Convoy delivered {cv.CargoSummary} to {planetSectors[cv.ToCamp].Def.Name}");
            }
        }

        /// <summary>
        /// Continuous real time: called every frame by the colony clock (AdvancePowerHours) and by the Planet Map while
        /// it is open. Each convoy loses exactly the game time that passed since it was last advanced and arrives the
        /// moment DaysLeft reaches 0.
        /// </summary>
        public void AdvanceSupplyConvoys()
        {
            AdvanceCrewTransfers(); // Fix #8: crew transfers move on the same continuous clock
            if (activeConvoys.Count == 0 || !RealtimeClock) return;
            double now = ClockSeconds();
            if (double.IsNaN(now)) return;
            List<string> arrived = null;
            for (int i = activeConvoys.Count - 1; i >= 0; i--)
            {
                var cv = activeConvoys[i];
                double last = cv.LastClockSeconds;
                cv.LastClockSeconds = now;
                if (double.IsNaN(last)) continue; // first look after a load or camp switch: start counting from now
                double hours = now - last;
                if (hours <= 0) continue; // paused, or the clock has not caught up yet
                cv.DaysLeft -= (float)(hours / 24.0);
                if (cv.DaysLeft > 1e-5f) continue;
                cv.DaysLeft = 0f;
                activeConvoys.RemoveAt(i);
                arrived ??= new List<string>();
                DeliverConvoy(cv, arrived);
                RaiseSupplyArrival(cv);
            }
            if (arrived != null && arrived.Count > 0 && UnityEngine.Application.isPlaying)
                GameDevTV.RTS.UI.MainGameHUD.Instance?.ShowNote(arrived);
        }

        /// <summary>Count of active supply convoys currently heading to <paramref name="campIndex"/>.</summary>
        public int IncomingConvoyCount(int campIndex)
        {
            int n = 0;
            foreach (var cv in activeConvoys) if (cv.ToCamp == campIndex) n++;
            return n;
        }

        /// <summary>
        /// Upfront Outpost Starter Checklist for the Planet Map founding panel (Brian 2026-12-19):
        /// shows exact materials/rations/water/fuel needed to build an outpost right away, plus the never-stranded guarantee.
        /// </summary>
        public string OutpostFoundingChecklist(int sectorIndex)
        {
            if (sectorIndex < 0 || sectorIndex >= planetSectors.Count) return "";
            var def = planetSectors[sectorIndex].Def;
            int idle = CampVolunteers().Count;
            bool crewOk = Roster.Count - MainGamePlanetData.CampCrew >= MainGamePlanetData.HomeMinimumCrew && idle >= MainGamePlanetData.CampCrew;
            int haveMats = GetStock(MainGameResourceId.Minerals);
            bool matsOk = haveMats >= MainGamePlanetData.CampMaterialsCost;
            int recMats = MainGamePlanetData.CampMaterialsCost + 15; // 20 packed + 15 reserve at Home for first Request Supplies pull
            bool rationsOk = AvailableRations >= MainGamePlanetData.CampRationsPacked;
            TripFuel(sectorIndex, false, out int ch4, out int o2);
            int haveCh4 = GetStock(MainGameResourceId.Methane), haveO2 = GetStock(MainGameResourceId.Oxidizer);
            bool fuelOk = haveCh4 >= ch4 && haveO2 >= o2;
            var v = VehicleFor(sectorIndex);
            bool vehOk = HasVehicle(v);

            string Tag(bool ok) => ok ? "<color=#8CFFA0>[OK]</color>" : "<color=#FFD27A>[NEED]</color>";
            var sb = new StringBuilder();
            sb.Append("<b>OUTPOST STARTER CHECKLIST:</b> ");
            sb.Append(Tag(crewOk)).Append($" {MainGamePlanetData.CampCrew} idle crew ({idle} ready)  ·  ");
            sb.Append(Tag(matsOk)).Append($" {MainGamePlanetData.CampMaterialsCost} Materials packed ({haveMats} here; recommend {recMats}+ at Home for Command Center 12 + Power + Hydroponics)  ·  ");
            sb.Append(Tag(rationsOk)).Append($" {MainGamePlanetData.CampRationsPacked} rations ({AvailableRations} ready)  ·  ");
            sb.Append(Tag(vehOk && fuelOk)).Append($" {VehicleName(v)} + {ch4} CH4 / {o2} O2");
            if (!MainGameCampFlavor.HasNearSurfaceIce(def.Specialty))
                sb.Append("\n<color=#FFD27A>Dry sector (no surface ice): pull Water from Home Base via Request Supplies once founded.</color>");
            sb.Append("\n<color=#9CE8FF>Never stranded:</color> right-click your outpost's Landing Pad / Command Center anytime to <b>Request Supplies</b> (Food, Materials, Water, or Fuel) from Home Base — electric Flatbed convoys need 0 methane.");
            return sb.ToString();
        }

        void ResetTransportForNewRun()
        {
            railLinks.Clear();
            activeConvoys.Clear();
        }

        void CaptureTransport(MainGameColonySnapshot snap)
        {
            snap.railLinks.Clear();
            foreach (var l in railLinks)
                snap.railLinks.Add(new MainGameRailLinkSave { campA = l.a, campB = l.b });
            snap.activeConvoys.Clear();
            foreach (var cv in activeConvoys)
            {
                snap.activeConvoys.Add(new MainGameSupplyConvoySave
                {
                    fromCamp = cv.FromCamp,
                    toCamp = cv.ToCamp,
                    kind = (int)cv.Kind,
                    amount = cv.Amount,
                    secondaryAmount = cv.SecondaryAmount,
                    vehicle = (int)cv.Vehicle,
                    byRail = cv.ByRail,
                    emergency = cv.Emergency,
                    shiftsLeft = cv.ShiftsLeft,
                    totalShifts = cv.TotalShifts,
                    daysTimed = true,
                    travelDays = cv.TravelDays,
                    daysLeft = cv.DaysLeft
                });
            }
        }

        void RestoreTransport(MainGameColonySnapshot snap)
        {
            railLinks.Clear();
            if (snap.railLinks != null)
            {
                foreach (var l in snap.railLinks)
                {
                    if (l == null || l.campA == l.campB) continue;
                    var p = NormalizePair(l.campA, l.campB);
                    if (!HasRailLink(p.a, p.b)) railLinks.Add(p);
                }
            }
            activeConvoys.Clear();
            if (snap.activeConvoys != null)
            {
                foreach (var s in snap.activeConvoys)
                {
                    if (s == null) continue;
                    if (s.daysTimed ? s.daysLeft <= 0f : s.shiftsLeft <= 0) continue;
                    // Saves from the first PR B build counted whole 7-day shifts: keep the same remaining days.
                    float travel = s.daysTimed ? Math.Max(s.travelDays, s.daysLeft) : Math.Max(1, s.totalShifts) * DaysPerOldWeek;
                    float left = s.daysTimed ? s.daysLeft : s.shiftsLeft * DaysPerOldWeek;
                    activeConvoys.Add(new MainGameSupplyConvoy
                    {
                        FromCamp = s.fromCamp,
                        ToCamp = s.toCamp,
                        Kind = (MainGameSupplyKind)s.kind,
                        Amount = s.amount,
                        SecondaryAmount = s.secondaryAmount,
                        Vehicle = (MainGameVehicle)s.vehicle,
                        ByRail = s.byRail,
                        Emergency = s.emergency,
                        ShiftsLeft = s.shiftsLeft,
                        TotalShifts = Math.Max(1, s.totalShifts),
                        TravelDays = Math.Max(travel, 1f / 24f),
                        DaysLeft = left
                    });
                }
            }
        }
    
        // ---------------- Fix #8: Request / Send Crew by Role from Home Base to an outpost ----------------

        readonly List<MainGameCrewTransfer> crewTransfers = new();
        public IReadOnlyList<MainGameCrewTransfer> CrewTransfers => crewTransfers;

        /// <summary>Role buttons offered for crew requests (ColonistTrait.None = any idle colonist).</summary>
        public static readonly ColonistTrait[] CrewRequestRoles =
        {
            ColonistTrait.Engineer, ColonistTrait.Builder, ColonistTrait.Grower, ColonistTrait.Scientist,
            ColonistTrait.Surveyor, ColonistTrait.Hauler, ColonistTrait.None
        };

        public static string CrewRoleName(ColonistTrait role) => role == ColonistTrait.None ? "Any colonist" : role.ToString();

        /// <summary>Home Base crew: the live roster while Home Base is in view, otherwise its stored crew.</summary>

        public int HomeCrewCount => CampCrewCount(0);

        static bool SavedIsIdle(MainGameColonistSave cs) => cs != null && (ColonistState)cs.state == ColonistState.Idle;
        static bool SavedHasRole(MainGameColonistSave cs, ColonistTrait role) =>
            role == ColonistTrait.None || (cs != null && ((ColonistTrait)cs.traits & role) != 0);

        /// <summary>Idle Home Base colonists matching <paramref name="role"/> who could be sent.</summary>
        public int HomeIdleCrewOfRole(ColonistTrait role)
        {
            int n = 0;
            if (ActiveCampIndex == 0)
            {
                foreach (var c in Roster) if (c.State == ColonistState.Idle && (role == ColonistTrait.None || c.Has(role))) n++;
            }
            else
            {
                foreach (var cs in planetSectors[0].Crew) if (SavedIsIdle(cs) && SavedHasRole(cs, role)) n++;
            }
            return n;
        }

        /// <summary>Crew already travelling from Home Base to <paramref name="outpost"/>.</summary>
        public int IncomingCrewCount(int outpost)
        {
            int n = 0;
            foreach (var t in crewTransfers) if (t.ToCamp == outpost) n++;
            return n;
        }

        bool HomeFuel(out int ch4, out int o2, out MainGameGameSnapshot homeSnap)
        {
            homeSnap = null;
            if (ActiveCampIndex == 0)
            {
                ch4 = GetStock(MainGameResourceId.Methane);
                o2 = GetStock(MainGameResourceId.Oxidizer);
                return true;
            }
            var home = planetSectors[0];
            if (!string.IsNullOrEmpty(home.SnapshotJson))
                homeSnap = JsonUtility.FromJson<MainGameGameSnapshot>(home.SnapshotJson);
            var col = homeSnap?.colony;
            ch4 = col != null ? SnapGetStock(col, MainGameResourceId.Methane) : 0;
            o2 = col != null ? SnapGetStock(col, MainGameResourceId.Oxidizer) : 0;
            return col != null;
        }

        /// <summary>
        /// Best crew-capable transport from Home Base to the outpost: Mars Rail / Maglev if linked, then Hopper, then
        /// Pressurized Rover (not to or from the poles). The Autonomous Cargo Flatbed is unmanned.
        /// Never-stranded safeguard (Brian approved 2026-12-20): when no normal crew transport is ready (missing fuel,
        /// no vehicle, under repair, or a polar outpost without a Hopper or rail), one colonist can ride the fuel-free
        /// emergency electric flatbed from Home Base, slower than the rover (EmergencyFlatbedSpeedPerDay).
        /// </summary>
        public bool SelectCrewTransport(int outpost, out MainGameVehicle vehicle, out bool byRail, out int ch4, out int o2, out string why)
            => SelectCrewTransport(outpost, out vehicle, out byRail, out ch4, out o2, out _, out why);

        public bool SelectCrewTransport(int outpost, out MainGameVehicle vehicle, out bool byRail, out int ch4, out int o2, out bool emergency, out string why)
        {
            vehicle = MainGameVehicle.None;
            byRail = false;
            emergency = false;
            ch4 = 0; o2 = 0;
            why = "";
            if (HasRailLink(0, outpost)) { byRail = true; return true; }
            HomeFuel(out int haveCh4, out int haveO2, out _);
            bool polar = outpost >= 0 && outpost < planetSectors.Count
                && planetSectors[outpost].Def.Specialty == MainGameSectorSpecialty.PolarIce;

            var problems = new List<string>();
            if (HasHopper && HopperRepairShifts == 0)
            {
                int hc = HasRoads ? Halve(MainGameMobilityData.HopperSupplyMethane) : MainGameMobilityData.HopperSupplyMethane;
                int ho = HasRoads ? Halve(MainGameMobilityData.HopperSupplyOxygen) : MainGameMobilityData.HopperSupplyOxygen;
                if (haveCh4 >= hc && haveO2 >= ho) { vehicle = MainGameVehicle.Hopper; ch4 = hc; o2 = ho; return true; }
                problems.Add($"Hopper needs {hc} CH4 + {ho} O2 at Home Base (has {haveCh4} + {haveO2})");
            }
            else if (HasHopper) problems.Add("Hopper is under repair");

            if (!polar)
            {
                if (HasRover && RoverRepairShifts == 0)
                {
                    int rc = HasRoads ? Halve(MainGameMobilityData.RoverSupplyMethane) : MainGameMobilityData.RoverSupplyMethane;
                    int ro = HasRoads ? Halve(MainGameMobilityData.RoverSupplyOxygen) : MainGameMobilityData.RoverSupplyOxygen;
                    if (haveCh4 >= rc && haveO2 >= ro) { vehicle = MainGameVehicle.PressurizedRover; ch4 = rc; o2 = ro; return true; }
                    problems.Add($"Pressurized Rover needs {rc} CH4 + {ro} O2 at Home Base (has {haveCh4} + {haveO2})");
                }
                else if (HasRover) problems.Add("Pressurized Rover is under repair");
            }

            if (problems.Count == 0)
                problems.Add(polar ? "polar outposts need a Hopper or Mars Rail" : "build a Pressurized Rover or Hopper, or link Mars Rail");
            // No normal crew transport is ready: offer the fuel-free emergency electric flatbed instead.
            vehicle = MainGameVehicle.AutonomousFlatbed;
            emergency = true;
            why = "";
            return true;
        }

        /// <summary>Short transport preview, e.g. "Hopper, 9 h".</summary>
        public string CrewTransportPreview(int outpost)
        {
            if (!SelectCrewTransport(outpost, out var v, out bool rail, out int ch4, out int o2, out bool emergency, out string why)) return why;
            if (emergency)
                return $"Emergency electric flatbed, {ConvoyTimeText(SupplyTravelDays(0, outpost, v, rail, true))}, 0 fuel";
            string name = rail ? "Maglev" : v == MainGameVehicle.Hopper ? "Hopper" : "Rover";
            string eta = ConvoyTimeText(SupplyTravelDays(0, outpost, v, rail, false));
            return rail ? $"{name}, {eta}, 0 fuel" : $"{name}, {eta}, {ch4} CH4+{o2} O2";
        }

        public string WhyCannotSendCrew(int outpost, ColonistTrait role)
        {
            if (!TerraformChapterActive) return "Finish the prologue contract first.";
            if (outpost <= 0 || outpost >= planetSectors.Count) return "Pick a founded outpost.";
            var s = planetSectors[outpost];
            if (!s.Founded || s.IsHome) return "No outpost here.";
            if (HomeCrewCount <= 1) return "Home Base must keep at least 1 colonist.";
            if (HomeIdleCrewOfRole(role) == 0)
            {
                string rn = role == ColonistTrait.None ? "colonist" : role.ToString();
                return $"No idle {rn} at Home Base.";
            }
            if (!SelectCrewTransport(outpost, out _, out _, out _, out _, out _, out string why)) return why;
            return "";
        }

        /// <summary>Send one idle Home Base colonist of <paramref name="role"/> to an existing outpost.</summary>
        public bool TrySendCrewToOutpost(int outpost, ColonistTrait role, List<string> log = null)
        {
            string why = WhyCannotSendCrew(outpost, role);
            if (why.Length > 0) { LastPlanetNote = why; log?.Add(why); return false; }
            SelectCrewTransport(outpost, out var v, out bool rail, out int ch4, out int o2, out bool emergency, out _);

            MainGameColonistSave moving = null;
            if (ActiveCampIndex == 0)
            {
                foreach (var c in Roster)
                    if (c.State == ColonistState.Idle && (role == ColonistTrait.None || c.Has(role))) { moving = SaveOf(c); Roster.Remove(c); break; }
            }
            else
            {
                var crew = planetSectors[0].Crew;
                foreach (var cs in crew) if (SavedIsIdle(cs) && SavedHasRole(cs, role)) { moving = cs; break; }
                if (moving != null) crew.Remove(moving);
            }
            if (moving == null) { LastPlanetNote = "No idle colonist at Home Base."; return false; }
            moving.state = (int)ColonistState.Idle;
            moving.jobTile = -1;

            if (ch4 > 0 || o2 > 0)
            {
                if (ActiveCampIndex == 0)
                {
                    TrySpendStock(MainGameResourceId.Methane, ch4);
                    TrySpendStock(MainGameResourceId.Oxidizer, o2);
                }
                else
                {
                    HomeFuel(out _, out _, out var homeSnap);
                    if (homeSnap?.colony != null)
                    {
                        SnapAddStock(homeSnap.colony, MainGameResourceId.Methane, -ch4);
                        SnapAddStock(homeSnap.colony, MainGameResourceId.Oxidizer, -o2);
                        planetSectors[0].SnapshotJson = JsonUtility.ToJson(homeSnap);
                    }
                }
                FuelMethaneBurned += ch4;
                FuelOxygenBurned += o2;
            }

            var t = new MainGameCrewTransfer { ToCamp = outpost, Role = role, Vehicle = v, ByRail = rail, Emergency = emergency, Colonist = moving };
            t.TravelDays = SupplyTravelDays(0, outpost, v, rail, emergency);
            t.DaysLeft = t.TravelDays;
            t.LastClockSeconds = ClockSeconds();
            crewTransfers.Add(t);
            SyncColonistLocations(); // departed: now on the travelling roster

            var dest = planetSectors[outpost];
            string fuelNote = rail || emergency ? "0 fuel, electric" : $"{ch4} CH4 + {o2} O2 fuel";
            LastPlanetNote = $"{moving.name} ({RoleName(moving)}) is travelling from Home Base to {dest.Def.Name} by {t.TransportName} ({fuelNote}). Arrives in {ConvoyTimeText(t.TravelDays)}.";
            log?.Add(LastPlanetNote);
            return true;
        }

        static string RoleName(MainGameColonistSave cs)
        {
            var tr = (ColonistTrait)(cs?.traits ?? 0);
            foreach (ColonistTrait t in new[] { ColonistTrait.Grower, ColonistTrait.Engineer, ColonistTrait.Builder,
                         ColonistTrait.Scientist, ColonistTrait.Surveyor, ColonistTrait.Hauler, ColonistTrait.Generalist })
                if ((tr & t) != 0) return t.ToString();
            return "Colonist";
        }

        void DeliverCrewTransfer(MainGameCrewTransfer t, List<string> log)
        {
            if (t?.Colonist == null || t.ToCamp <= 0 || t.ToCamp >= planetSectors.Count) return;
            var dest = planetSectors[t.ToCamp];
            t.Colonist.state = (int)ColonistState.Idle;
            t.Colonist.jobTile = -1;
            if (t.ToCamp == ActiveCampIndex) Roster.Add(ColonistOf(t.Colonist, Week));
            else dest.Crew.Add(t.Colonist);
            log?.Add($"{t.Who} arrived at {dest.Def.Name} from Home Base by {t.TransportName} and joined the outpost crew.");
        }

        /// <summary>Old weekly lump (colonies without the real-time clock): move crew transfers on by 7 days.</summary>
        void TickCrewTransfersWeekly(List<string> log)
        {
            if (RealtimeClock) { AdvanceCrewTransfers(); return; }
            for (int i = crewTransfers.Count - 1; i >= 0; i--)
            {
                var t = crewTransfers[i];
                t.DaysLeft -= DaysPerOldWeek;
                if (t.DaysLeft > 1e-5f) continue;
                t.DaysLeft = 0f;
                crewTransfers.RemoveAt(i);
                DeliverCrewTransfer(t, log);
                SyncColonistLocations(); // arrived: now on the destination camp roster
                RaiseCrewArrival(t);
            }
        }

        /// <summary>Continuous real time: same clock-delta pattern as AdvanceSupplyConvoys.</summary>
        public void AdvanceCrewTransfers()
        {
            if (crewTransfers.Count == 0 || !RealtimeClock) return;
            double now = ClockSeconds();
            if (double.IsNaN(now)) return;
            List<string> arrived = null;
            for (int i = crewTransfers.Count - 1; i >= 0; i--)
            {
                var t = crewTransfers[i];
                double last = t.LastClockSeconds;
                t.LastClockSeconds = now;
                if (double.IsNaN(last)) continue;
                double hours = now - last;
                if (hours <= 0) continue;
                t.DaysLeft -= (float)(hours / 24.0);
                if (t.DaysLeft > 1e-5f) continue;
                t.DaysLeft = 0f;
                crewTransfers.RemoveAt(i);
                arrived ??= new List<string>();
                DeliverCrewTransfer(t, arrived);
                SyncColonistLocations(); // arrived: now on the destination camp roster
                RaiseCrewArrival(t);
            }
            if (arrived != null && arrived.Count > 0 && UnityEngine.Application.isPlaying)
                GameDevTV.RTS.UI.MainGameHUD.Instance?.ShowNote(arrived);
        }

        void ResetCrewTransfers() => crewTransfers.Clear();

        void CaptureCrewTransfers(MainGameColonySnapshot snap)
        {
            snap.crewTransfers ??= new List<MainGameCrewTransferSave>();
            snap.crewTransfers.Clear();
            foreach (var t in crewTransfers)
            {
                snap.crewTransfers.Add(new MainGameCrewTransferSave
                {
                    toCamp = t.ToCamp, role = (int)t.Role, vehicle = (int)t.Vehicle, byRail = t.ByRail, emergency = t.Emergency,
                    colonist = t.Colonist, travelDays = t.TravelDays, daysLeft = t.DaysLeft
                });
            }
        }

        void RestoreCrewTransfers(MainGameColonySnapshot snap)
        {
            crewTransfers.Clear();
            if (snap?.crewTransfers == null) return;
            foreach (var s in snap.crewTransfers)
            {
                if (s == null || s.colonist == null || s.daysLeft <= 0f) continue;
                if (s.toCamp <= 0 || s.toCamp >= planetSectors.Count) continue;
                crewTransfers.Add(new MainGameCrewTransfer
                {
                    ToCamp = s.toCamp, Role = (ColonistTrait)s.role, Vehicle = (MainGameVehicle)s.vehicle, ByRail = s.byRail,
                    // Older saves have no emergency flag and never sent crew by flatbed.
                    Emergency = s.emergency || (!s.byRail && (MainGameVehicle)s.vehicle == MainGameVehicle.AutonomousFlatbed),
                    Colonist = s.colonist, TravelDays = Math.Max(Math.Max(s.travelDays, s.daysLeft), 1f / 24f), DaysLeft = s.daysLeft
                });
            }
        }
    }
}
