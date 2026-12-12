using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Starship battery (Brian t261u, approved 2026-12-09). The ship (camp) powers buildings from a finite charge, so it
    /// only bridges the landing until a real generator is up. Each powered building the battery is actually powering
    /// drains it by one a colony week (the ship rooms count as one). Buildings a real generator reaches (directly or by
    /// cable) cost the battery nothing. At zero the ship stops being a power source, like the camp in a dust storm today.
    /// In a storm the camp is dark: the battery powers nothing and does not drain.
    /// Starship hookup (Brian t480u/t481u, approved 2026-12-11): once the Starship is cabled to a real generator
    /// (Connect Power on the ship), the ship rooms drain nothing and spare generator power recharges the battery by
    /// one building-week per spare power unit a week, up to ShipBatteryStart. Spare power is the output of the generators
    /// on the ship's grid minus one unit for each finished power-needing building on that grid (and one for the ship rooms
    /// once a Hydroponics Rack is fitted).
    /// </summary>
    public sealed partial class MainGameColony
    {
        /// <summary>Charge left, in building-weeks.</summary>
        public int ShipBattery { get; private set; } = MainGameData.ShipBatteryStart;
        bool shipBatteryLowWarned;
        bool shipBatteryEmptyNoted;

        /// <summary>The ship counts as a power source: charge left and no dust storm.</summary>
        public bool ShipBatteryOnline => !SolarDarkened && ShipBattery > 0;

        public int ShipBatteryPercent =>
            (int)Math.Round(100.0 * Math.Clamp(ShipBattery, 0, MainGameData.ShipBatteryStart) / MainGameData.ShipBatteryStart);

        void ResetShipBattery()
        {
            ShipBattery = MainGameData.ShipBatteryStart;
            shipBatteryLowWarned = false;
            shipBatteryEmptyNoted = false;
        }

        /// <summary>Tests and probes.</summary>
        public void DebugSetShipBattery(int charge) => ShipBattery = Math.Max(0, charge);

        /// <summary>How many buildings the battery is powering right now (finished, need power, no real generator in reach).</summary>
        public int ShipBatteryLoad()
        {
            if (!ShipBatteryOnline) return 0;
            int n = 0;
            foreach (var t in Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || t.Broken) continue;
                if (!MainGameData.Get(t.Building).NeedsPower) continue;
                if (SiteOnTile(t.Index)) continue;
                if (HasGeneratorPath(t.Index)) continue;
                n++;
            }
            // Ship rooms (Hydroponics Racks) run on the Command Post tile and count as one building.
            if (AnyHydroRackComplete)
            {
                int home = HomeTileIndex();
                if (home >= 0 && !HasGeneratorPath(home)) n++;
            }
            return n;
        }

        /// <summary>The Command Post is wired to a real generator (directly in reach or by cable).</summary>
        public bool ShipOnGeneratorPower()
        {
            int home = HomeTileIndex();
            return home >= 0 && Board.At(home).Building == MainGameBuildingId.CommandPost && HasGeneratorPath(home);
        }

        /// <summary>Generator output on the ship's grid minus what that grid's buildings use (1 each), never below 0.</summary>
        public int ShipSparePower()
        {
            int home = HomeTileIndex();
            if (home < 0 || !HasGeneratorPath(home)) return 0;
            int reach = PowerReach();
            var q = new Queue<int>();
            var seen = new HashSet<int> { home };
            q.Enqueue(home);
            int output = 0, used = AnyHydroRackComplete ? 1 : 0;
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                var ct = Board.At(cur);
                if (cur != home)
                {
                    if (IsGeneratorNow(ct)) output += PowerFor(ct);
                    else if (MainGameData.Get(ct.Building).NeedsPower) used++;
                }
                foreach (var t in Board.Tiles)
                {
                    if (t.Building == MainGameBuildingId.None || t.Broken || seen.Contains(t.Index)) continue;
                    if (Dist(cur, t.Index) > reach || SiteOnTile(t.Index)) continue;
                    seen.Add(t.Index);
                    q.Enqueue(t.Index);
                }
            }
            return Math.Max(0, output - used);
        }

        /// <summary>Weeks of charge the next End Week adds (0 when full, off the grid, or nothing spare).</summary>
        public int ShipRechargePerWeek() =>
            ShipBattery >= MainGameData.ShipBatteryStart ? 0 : ShipSparePower() * MainGameData.ShipBatteryRechargePerSparePower;

        /// <summary>Right-click menu line for the Starship: battery and where its power comes from.</summary>
        string StarshipPowerMenuLine(int tile)
        {
            if (cableJob != null && cableJob.Target == tile) return CableProgressTextFor(tile);
            string s = ShipBatteryStatus();
            if (ShipOnGeneratorPower()) return s;
            return AnyGeneratorOnBoard()
                ? s + "\nNot on generator power yet: choose Connect Power to run a cable to a generator."
                : s + "\nBuild a Kilopower Unit, Windmill or Solar Array, then Connect Power here to run the ship off it.";
        }

        public int ShipBatteryDrainPerWeek() => ShipBatteryLoad() * MainGameData.ShipBatteryDrainPerBuilding;

        /// <summary>Whole weeks of charge left at today's draw, or -1 when nothing is drawing.</summary>
        public int ShipBatteryWeeksLeft()
        {
            int d = ShipBatteryDrainPerWeek();
            if (d <= 0) return -1;
            return (ShipBattery + d - 1) / d;
        }

        /// <summary>HUD text: "Ship battery 9 wk left (56%)", "Ship battery empty", and so on.</summary>
        public string ShipBatteryStatus()
        {
            if (ShipOnGeneratorPower())
            {
                if (ShipBattery >= MainGameData.ShipBatteryStart)
                    return $"Ship battery 100% (full, on generator power)";
                int up = ShipRechargePerWeek();
                string state = up > 0 ? $"recharging +{up} wk a week" : "on generator power, no spare power to recharge";
                return ShipBattery <= 0
                    ? $"Ship battery empty ({state})"
                    : $"Ship battery {ShipBatteryPercent}% ({state})";
            }
            if (ShipBattery <= 0) return "Ship battery empty";
            if (SolarDarkened) return $"Ship battery {ShipBatteryPercent}% (offline in the storm)";
            int weeks = ShipBatteryWeeksLeft();
            return weeks < 0
                ? $"Ship battery {ShipBatteryPercent}% (no draw)"
                : $"Ship battery {weeks} wk left ({ShipBatteryPercent}%)";
        }

        /// <summary>End Week: drain for the week just run, then the one-time low and empty notes.</summary>
        void SettleShipBattery(List<string> log)
        {
            int up = ShipRechargePerWeek();
            int d = ShipBatteryDrainPerWeek();
            if (up > 0)
            {
                int before = ShipBattery;
                ShipBattery = Math.Min(MainGameData.ShipBatteryStart, ShipBattery + up);
                if (ShipBattery > 0) shipBatteryEmptyNoted = false;
                if (ShipBattery > MainGameData.ShipBatteryLowWeeks) shipBatteryLowWarned = false;
                if (before < MainGameData.ShipBatteryStart && ShipBattery >= MainGameData.ShipBatteryStart)
                    log?.Add(MainGameData.ShipBatteryFullNote);
            }
            if (d <= 0) return;
            ShipBattery = Math.Max(0, ShipBattery - d);
            if (ShipBattery == 0)
            {
                if (!shipBatteryEmptyNoted)
                {
                    shipBatteryEmptyNoted = true;
                    log?.Add(MainGameData.ShipBatteryEmptyNote);
                }
                return;
            }
            int weeks = ShipBatteryWeeksLeft();
            if (!shipBatteryLowWarned && weeks > 0 && weeks <= MainGameData.ShipBatteryLowWeeks)
            {
                shipBatteryLowWarned = true;
                log?.Add(MainGameData.ShipBatteryLowNote);
            }
        }

        void CaptureShipBattery(MainGameColonySnapshot s)
        {
            s.shipBattery = ShipBattery;
            s.shipBatteryLowWarned = shipBatteryLowWarned;
            s.shipBatteryEmptyNoted = shipBatteryEmptyNoted;
        }

        /// <summary>Saves from before the battery (no field, -1) start with a full charge.</summary>
        void ApplyShipBattery(MainGameColonySnapshot s)
        {
            ShipBattery = s.shipBattery >= 0 ? s.shipBattery : MainGameData.ShipBatteryStart;
            shipBatteryLowWarned = s.shipBattery >= 0 && s.shipBatteryLowWarned;
            shipBatteryEmptyNoted = s.shipBattery >= 0 && s.shipBatteryEmptyNoted;
        }
    }
}
