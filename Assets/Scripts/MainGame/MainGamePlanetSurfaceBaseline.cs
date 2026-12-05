using GameDevTV.RTS.Environment;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Locked Planet 1 (Easy) surface + close-up ground read. Do not lower without an explicit art pass.
    /// Spec: docs/specs/2026-11-28-closeup-ground-baseline.md
    /// </summary>
    public static class MainGamePlanetSurfaceBaseline
    {
        public const string ResourcePath = "Planet 1 - Easy";

        public const int MapGrid = 176;
        public const float HeightAmplitude = 54f;
        public const float DetailTiling = 32f;
        public const int BakedGeometryRevision = 1;

        /// <summary>Min mesh Y span vs DEM (see PlanetGenerator.NeedsReliefRegenForHeightAuthoring).</summary>
        public const float MinMeshSpanFractionOfAmplitude = 0.5f;

        public static bool Validate(PlanetConfig config, out string mismatch)
        {
            mismatch = null;
            if (config == null)
            {
                mismatch = "PlanetConfig is null";
                return false;
            }

            if (config.MapWidth < MapGrid || config.MapHeight < MapGrid)
                mismatch = $"mesh grid {config.MapWidth}x{config.MapHeight} (locked {MapGrid}²)";
            else if (config.HeightAmplitude + 0.01f < HeightAmplitude)
                mismatch = $"HeightAmplitude {config.HeightAmplitude} (locked {HeightAmplitude})";
            else if (Mathf.Abs(config.DetailTiling - DetailTiling) > 0.01f)
                mismatch = $"DetailTiling {config.DetailTiling} (locked {DetailTiling})";
            else if (!config.UseAuthoritativeBakedMesh)
                mismatch = "UseAuthoritativeBakedMesh must stay on";
            else if (config.BakedGeometryRevision < BakedGeometryRevision)
                mismatch = $"BakedGeometryRevision {config.BakedGeometryRevision} (locked ≥ {BakedGeometryRevision})";
            else if (config.Heightmap == null || config.AlbedoMap == null || config.NormalMap == null)
                mismatch = "DEM / albedo / normal maps required";

            return mismatch == null;
        }

        public static void AssertOnMainGameBoot(PlanetGenerator planet)
        {
            if (!MainGameController.IsActive) return;
            var config = planet != null ? planet.Config : Resources.Load<PlanetConfig>(ResourcePath);
            if (!Validate(config, out string why))
                Debug.LogError($"[MainGamePlanetSurfaceBaseline] Planet surface drifted from locked baseline: {why}");
        }
    }
}