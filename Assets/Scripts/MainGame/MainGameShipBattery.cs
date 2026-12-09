using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Starship battery (Brian t261u, approved 2026-12-09). The ship (camp) powers buildings from a finite charge, so it
    /// only bridges the landing until a real generator is up. Each powered building the battery is actually powering
    /// drains it by one a colony week (the ship rooms count as one). Buildings a real generator reaches (directly or by
    /// cable) cost the battery nothing. At zero the ship stops being a power source, like the camp in a dust storm today.
    /// It does not recharge. In a storm the camp is dark: the battery powers nothing and does not drain.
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
            int d = ShipBatteryDrainPerWeek();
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
