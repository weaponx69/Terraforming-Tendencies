using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Keeps Mars ground readable at RTS camera angles without the old
    /// "force Mobile + disable aniso + skip a mip" blur. Adjusts every few seconds from live FPS.
    /// </summary>
    public static class MainGameGroundVisualTuning
    {
        /// <summary>Close zoom always keeps full mips + aniso — no emergency blur on the camp pad.</summary>
        public const bool LockCloseupGroundQuality = true;

        const int FpsHigh = 46;
        const int FpsMid = 34;
        const int FpsLow = 24;
        const int FpsEmergency = 20;
        const int EmergencyStreakRequired = 3;
        const float CloseupZoomFactor = 1.25f;

        static int level = -1;
        static int emergencyStreak;
        static float nextReview;
        static bool savedQualityState;
        static int savedGlobalMipLimit;
        static AnisotropicFiltering savedAniso;

        /// <summary>Call once when prologue performance budget applies.</summary>
        public static void Bootstrap()
        {
            savedGlobalMipLimit = QualitySettings.globalTextureMipmapLimit;
            savedAniso = QualitySettings.anisotropicFiltering;
            savedQualityState = true;
            level = -1;
            nextReview = 0f;
            ReviewSoon();
        }

        public static void Restore()
        {
            if (savedQualityState)
            {
                QualitySettings.globalTextureMipmapLimit = savedGlobalMipLimit;
                QualitySettings.anisotropicFiltering = savedAniso;
                savedQualityState = false;
            }
            level = -1;
        }

        public static void Tick()
        {
            if (!MainGameController.IsActive || !Application.isPlaying) return;
            if (Time.unscaledTime < nextReview) return;
            nextReview = Time.unscaledTime + 2.5f;

            int fps = MainGameFpsMonitor.LastSecondFps;
            if (level == -2 && (fps >= FpsMid || (LockCloseupGroundQuality && IsCloseupCamera())))
            {
                emergencyStreak = 0;
                ApplyLevel(fps >= FpsHigh ? 2 : 1);
                return;
            }
            if (fps <= 0)
                fps = Mathf.RoundToInt(1f / Mathf.Max(Time.unscaledDeltaTime, 0.0001f));

            int want = fps >= FpsHigh ? 2 : fps >= FpsMid ? 1 : fps >= FpsLow ? 0 : -1;
            want = BoostForCameraZoom(want, fps);

            if (fps < FpsEmergency || want < 0)
            {
                if (LockCloseupGroundQuality && IsCloseupCamera())
                {
                    emergencyStreak = 0;
                    ApplyLevel(Mathf.Max(want, 1));
                    return;
                }
                emergencyStreak++;
                if (emergencyStreak >= EmergencyStreakRequired && level != -2)
                    ApplyEmergencySoftening();
                return;
            }

            emergencyStreak = 0;
            if (want != level)
                ApplyLevel(want);
        }

        /// <summary>Close or far zoom needs aniso even when FPS is only "mid".</summary>
        static bool IsCloseupCamera()
        {
            if (PlayerInput.Instance == null) return false;
            float zoom = PlayerInput.Instance.PlaytestZoomDistance;
            if (zoom <= 0f) return false;
            return zoom <= PlayerInput.Instance.PlaytestMinZoom * CloseupZoomFactor;
        }

        static int BoostForCameraZoom(int want, int fps)
        {
            float zoom = PlayerInput.Instance != null ? PlayerInput.Instance.PlaytestZoomDistance : 0f;
            if (zoom <= 0f) return want;
            float min = PlayerInput.Instance.PlaytestMinZoom;
            float max = PlayerInput.Instance.PlaytestMaxZoom;
            bool close = zoom <= min * CloseupZoomFactor;
            bool far = zoom >= max * 0.85f;
            if (LockCloseupGroundQuality && close)
                return Mathf.Max(want, fps >= FpsMid ? 2 : 1);
            if (!close && !far || fps < FpsLow) return want;
            return Mathf.Max(want, fps >= FpsMid ? 2 : 1);
        }

        public static int CurrentLevel => level;

        /// <summary>After burst spawn, hold sharp ground while FPS is acceptable (QC / screenshots).</summary>
        public static void ForceHighQualityForSampling()
        {
            if (!MainGameController.IsActive) return;
            emergencyStreak = 0;
            int fps = MainGameFpsMonitor.LastSecondFps;
            if (fps <= 0)
                fps = Mathf.RoundToInt(1f / Mathf.Max(Time.unscaledDeltaTime, 0.0001f));
            int want = fps >= FpsHigh ? 2 : fps >= FpsMid ? 1 : fps >= FpsLow ? 0 : -1;
            if (want >= 0)
            {
                want = BoostForCameraZoom(want, fps);
                ApplyLevel(want);
            }
            nextReview = Time.unscaledTime + 12f;
        }

        public static string DiagnosticsLine()
        {
            return $"groundTuning level={level} mip={QualitySettings.globalTextureMipmapLimit} " +
                   $"aniso={QualitySettings.anisotropicFiltering} emergencyStreak={emergencyStreak}";
        }

        static void ReviewSoon() => nextReview = 0f;

        static void ApplyLevel(int want)
        {
            level = want;
            QualitySettings.globalTextureMipmapLimit = 0;
            QualitySettings.anisotropicFiltering = want >= 2
                ? AnisotropicFiltering.ForceEnable
                : AnisotropicFiltering.Enable;
            int aniso = want >= 2 ? 16 : 6;
            SharpenPlanetTextures(aniso);
            BoostPlanetDetailOnMaterial(want);
        }

        static void ApplyEmergencySoftening()
        {
            if (LockCloseupGroundQuality && IsCloseupCamera())
            {
                ApplyLevel(1);
                return;
            }
            level = -2;
            QualitySettings.globalTextureMipmapLimit = 1;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
        }

        /// <summary>After planet material is built or config changes.</summary>
        public static void SharpenPlanetTextures(int anisoLevel = 4)
        {
            var planet = PlanetGenerator.Instance;
            var config = planet != null ? planet.Config : null;
            if (config == null)
            {
                config = Resources.Load<PlanetConfig>("Planet 1 - Easy");
            }
            if (config == null) return;

            TouchTexture(config.AlbedoMap, anisoLevel);
            TouchTexture(config.NormalMap, Mathf.Min(anisoLevel, 8));
            TouchTexture(config.DetailAlbedoMap, anisoLevel);
            TouchTexture(config.DetailNormalMap, Mathf.Min(anisoLevel, 8));
            SyncPlanetMaterialAniso(anisoLevel);
        }

        static void SyncPlanetMaterialAniso(int anisoLevel)
        {
            var planet = PlanetGenerator.Instance;
            if (planet == null || !planet.TryGetComponent<MeshRenderer>(out var mr) || mr.sharedMaterial == null)
                return;
            var mat = mr.sharedMaterial;
            if (mat.mainTexture is Texture2D albedo)
                albedo.anisoLevel = Mathf.Clamp(anisoLevel, 1, 16);
            if (mat.HasProperty("_NormalMap") && mat.GetTexture("_NormalMap") is Texture2D hdrpNrm)
                hdrpNrm.anisoLevel = Mathf.Clamp(anisoLevel, 1, 16);
            if (mat.HasProperty("_DetailMap") && mat.GetTexture("_DetailMap") is Texture2D hdrpDet)
                hdrpDet.anisoLevel = Mathf.Clamp(anisoLevel, 1, 16);
            if (mat.HasProperty("_MaskMap") && mat.GetTexture("_MaskMap") is Texture2D hdrpMask)
                hdrpMask.anisoLevel = Mathf.Clamp(anisoLevel, 1, 8);
            if (mat.HasProperty("_BumpMap") && mat.GetTexture("_BumpMap") is Texture2D nrm)
                nrm.anisoLevel = Mathf.Clamp(anisoLevel, 1, 8);
            if (mat.HasProperty("_DetailAlbedoMap") && mat.GetTexture("_DetailAlbedoMap") is Texture2D det)
                det.anisoLevel = Mathf.Clamp(anisoLevel, 1, 16);
        }

        static void BoostPlanetDetailOnMaterial(int want)
        {
            var planet = PlanetGenerator.Instance;
            if (planet == null || !planet.TryGetComponent<MeshRenderer>(out var mr) || mr.sharedMaterial == null)
                return;
            var mat = mr.sharedMaterial;
            if (mat.HasProperty("_DetailAlbedoScale"))
            {
                float grit = want >= 2 ? 0.75f : want >= 1 ? 0.66f : 0.58f;
                mat.SetFloat("_DetailAlbedoScale", grit);
            }
            if (mat.HasProperty("_DetailNormalScale"))
            {
                float dn = want >= 2 ? 0.50f : want >= 1 ? 0.44f : 0.38f;
                mat.SetFloat("_DetailNormalScale", dn);
            }
            if (mat.HasProperty("_NormalScale"))
            {
                float bump = want >= 2 ? 0.90f : want >= 1 ? 0.80f : 0.70f;
                mat.SetFloat("_NormalScale", bump);
            }
            if (mat.HasProperty("_DetailAlbedoMapScale"))
            {
                float grit = want >= 2 ? 1.12f : want >= 1 ? 0.9f : 0.72f;
                mat.SetFloat("_DetailAlbedoMapScale", grit);
            }
            if (mat.HasProperty("_BumpScale"))
            {
                float bump = want >= 2 ? 1.42f : want >= 1 ? 1.28f : 1.12f;
                mat.SetFloat("_BumpScale", bump);
            }
        }

        static void TouchTexture(Texture2D tex, int aniso)
        {
            if (tex == null || aniso <= 0) return;
            tex.anisoLevel = Mathf.Clamp(aniso, 1, 16);
            tex.filterMode = FilterMode.Trilinear;
        }
    }

}