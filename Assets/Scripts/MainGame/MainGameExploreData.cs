using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>M74–M77 Light Explore (approved 2026-12-19): rover recon and survey anomaly constants.</summary>
    public static class MainGameExploreData
    {
        public const int ReconMethane = 2;
        public const int ReconOxygen = 4;
        public const int ReconShifts = 2;
        /// <summary>Hidden deposit pads revealed within this hex range of the Command Post.</summary>
        public const int ReconPadHexRadius = 8;

        /// <summary>Stable cluster id for survey anomalies (works with negative axial coords).</summary>
        public static int PackClusterKey(Vector2Int cell) => unchecked(cell.x * 1000003 + cell.y);
    }

    public enum MainGameExploreAnomalyKind
    {
        None = 0,
        Meteorite = 1,
        Brine = 2,
        Cave = 3
    }

    /// <summary>One-time anomaly choice card (M77) shown through the week briefing UI.</summary>
    public sealed class MainGameExploreDilemma
    {
        public MainGameExploreAnomalyKind Kind;
        public int ClusterKey;
        public string Speaker = "";
        public string Role = "";
        public string Speech = "";
        public string OptionA = "";
        public string OptionB = "";
    }
}