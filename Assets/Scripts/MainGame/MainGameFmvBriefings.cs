using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// PK item 48 (Brian t746u-t747u, approved 2026-12-16; built t756u): FMV comms briefings. Six short Mission Director
    /// transmissions streamed from StreamingAssets/FMV at the game's teaching moments. Text and ids only; no rule changes.
    /// </summary>
    public static class MainGameFmvBriefingData
    {
        public sealed class Briefing
        {
            public string Id;
            /// <summary>File name without extension (".mp4" for WebGL, ".webm" VP8 for desktop players and the Linux editor).</summary>
            public string File;
            public string Caption;
        }

        public const string TouchdownFindIce = "touchdown_find_ice";
        public const string PowerBatteryWarning = "power_battery_warning";
        public const string ScienceLabResearch = "science_lab_research";
        public const string PressurizedRoverPlanetMap = "pressurized_rover_planet_map";
        public const string FirstDustStorm = "first_dust_storm";
        public const string EarthIndependence = "earth_independence";

        public static readonly Briefing[] All =
        {
            new() { Id = TouchdownFindIce, File = "touchdown-find-ice-comms",
                Caption = "Commander, touchdown confirmed\u2014welcome to Mars. First priority is water. Send a survey team out to locate an ice aquifer before ship reserves run low." },
            new() { Id = PowerBatteryWarning, File = "power-battery-warning-comms",
                Caption = "Commander, ship battery is draining fast. Build solar arrays or windmills, and link them with power cords before the grid drops offline." },
            new() { Id = ScienceLabResearch, File = "science-lab-research-comms",
                Caption = "The Science Lab is online. Assign a scientist and open Research\u2014unlocking Sabatier fuel and new tech is how this colony grows." },
            new() { Id = PressurizedRoverPlanetMap, File = "pressurized-rover-planet-map-comms",
                Caption = "Rover schematics are ready. Open the Planet Map, build your Pressurized Rover, and launch into neighboring sectors for fresh ice and iron." },
            new() { Id = FirstDustStorm, File = "first-dust-storm-comms",
                Caption = "Dust storm inbound, Commander. Solar output is going to plunge\u2014keep your windmills spinning, watch the battery, and brace for the front." },
            new() { Id = EarthIndependence, File = "earth-independence-comms",
                Caption = "It's official\u2014your colony is self-sustaining. You don't need Earth supply drops anymore. Mars has a permanent home. Well done, Commander." },
        };

        public static Briefing Get(string id)
        {
            foreach (var b in All) if (b.Id == id) return b;
            return null;
        }
    }

    /// <summary>PK item 48: which FMV briefings this save has already played (once per save).</summary>
    public sealed partial class MainGameColony
    {
        readonly HashSet<string> fmvBriefingsPlayed = new();

        /// <summary>False on a save from before item 48: the comms player marks moments already passed as seen, silently.</summary>
        public bool FmvBriefingsTracked { get; private set; }

        public bool FmvBriefingPlayed(string id) => !string.IsNullOrEmpty(id) && fmvBriefingsPlayed.Contains(id);

        public void MarkFmvBriefingPlayed(string id)
        {
            if (!string.IsNullOrEmpty(id)) fmvBriefingsPlayed.Add(id);
        }

        public void MarkFmvBriefingsTracked() => FmvBriefingsTracked = true;

        void ResetFmvBriefings()
        {
            fmvBriefingsPlayed.Clear();
            FmvBriefingsTracked = true;
        }

        void CaptureFmvBriefings(MainGameColonySnapshot s)
        {
            s.fmvBriefingsSaved = true;
            s.fmvBriefingsPlayed = new List<string>(fmvBriefingsPlayed);
        }

        void ApplyFmvBriefings(MainGameColonySnapshot s)
        {
            fmvBriefingsPlayed.Clear();
            bool saved = s != null && s.fmvBriefingsSaved;
            if (saved && s.fmvBriefingsPlayed != null)
                foreach (var id in s.fmvBriefingsPlayed)
                    if (!string.IsNullOrEmpty(id)) fmvBriefingsPlayed.Add(id);
            FmvBriefingsTracked = saved;
        }
    }
}
