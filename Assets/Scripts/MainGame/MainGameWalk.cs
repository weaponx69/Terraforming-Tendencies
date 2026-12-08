using GameDevTV.RTS.Player;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-41 (PK item 36, Brian t116u-t118u): walking is real time, work is colony time.
    /// At 1x a suited colonist walks about 1 m/s (1 m = 0.4 world units), scaled by Time.timeScale for 2x and 4x.
    /// PK item 37 (t122u) replaced the walking clock-hold: the colony clock simply runs (1x = real time) and walks
    /// happen in work hours at 1 m/s of colony time.
    /// </summary>
    public static class MainGameWalk
    {
        /// <summary>World units per metre is 0.4 (a 1.8 m colonist is 0.72 units).</summary>
        public const float MetersPerUnit = 2.5f;
        public const float WalkMetersPerSecond = 1f;
        public const float WalkUnitsPerSecond = WalkMetersPerSecond / MetersPerUnit;

        /// <summary>Centre-to-centre distance of neighbouring hex tiles, in world units.</summary>
        public static float HexUnits => ColonyTileGrid.TileSize * 1.7320508f;

        public static float HexMeters => HexUnits * MetersPerUnit;

        /// <summary>Seconds (at 1x) to walk <paramref name="tiles"/> hexes.</summary>
        public static float SecondsForTiles(float tiles) => tiles * HexUnits / WalkUnitsPerSecond;

        /// <summary>"40 s" / "about 2 min".</summary>
        public static string DurationText(float seconds)
        {
            if (seconds < 90f) return $"{Mathf.Max(1, Mathf.RoundToInt(seconds))} s";
            return $"about {Mathf.Max(2, Mathf.RoundToInt(seconds / 60f))} min";
        }

    }
}
