using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Stronger day/night driven by the real-time colony clock (<see cref="MainGameTimeLapse.HourOfDay"/>).
    /// Climate still owns barren→blue colours; this multiplies brightness, rotates the sun, warms dusk, and
    /// drives camp-lamp brightness so night stays playable.
    /// </summary>
    public static class MainGameDayNight
    {
        public const float MidnightDayFactor = 0.22f;
        public const float NoonDayFactor = 1f;
        public const float BaseSunIntensity = 1.05f;
        public const float StormDayMul = 0.65f;

        public static float LastDayFactor { get; private set; } = 1f;
        public static float LastDuskWarm { get; private set; }
        public static float LastSunElevation { get; private set; }
        public static float LastSunYaw { get; private set; }

        /// <summary>Hour → dayFactor (1 noon, ~0.22 midnight), dusk warm (0–1), sun elevation degrees, yaw degrees.</summary>
        public static void Evaluate(float hourOfDay, out float dayFactor, out float duskWarm, out float elevationDeg, out float yawDeg)
        {
            float hour = Mathf.Repeat(hourOfDay, 24f);
            // Elevation: 0° at 06:00 / 18:00, +90° at noon, −90° at midnight.
            float elevNorm = Mathf.Sin((hour - 6f) / 12f * Mathf.PI);
            elevationDeg = elevNorm * 90f;
            yawDeg = hour / 24f * 360f - 90f;

            float day01 = Mathf.SmoothStep(0f, 1f, elevNorm * 0.5f + 0.5f);
            dayFactor = Mathf.Lerp(MidnightDayFactor, NoonDayFactor, day01);

            // Warm bloom near sunrise/sunset while the sun is near the horizon.
            float nearHorizon = 1f - Mathf.Clamp01(Mathf.Abs(elevNorm) / 0.45f);
            duskWarm = nearHorizon * nearHorizon;
        }

        /// <summary>After climate paints base sky/ambient, fold in the clock and dust-storm darkening.</summary>
        public static void ApplyAfterClimate(float skyProgress, Color zenith, Color horizon, Color sunset)
        {
            if (!MainGameController.IsActive) return;

            float hour = 8f;
            bool storm = false;
            var clock = MainGameTimeLapse.Instance;
            if (clock != null) hour = clock.HourOfDay;
            var colony = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (colony != null) storm = colony.DustStormActive;

            Evaluate(hour, out float dayFactor, out float duskWarm, out float elev, out float yaw);
            if (storm) dayFactor *= StormDayMul;

            LastDayFactor = dayFactor;
            LastDuskWarm = duskWarm;
            LastSunElevation = elev;
            LastSunYaw = yaw;

            ApplySun(elev, yaw, dayFactor);
            ApplyAmbientAndSky(skyProgress, zenith, horizon, sunset, dayFactor, duskWarm);
            MainGameCampLights.SetNightBrightness(1f - dayFactor);
        }

        /// <summary>Each frame while MainGame runs so 10x/100x/1000x still move the sun when climate is idle.</summary>
        public static void Tick()
        {
            if (!MainGameController.IsActive) return;
            float sky = GameDevTV.RTS.Environment.ClimateVisualStages.LastSkyProgress;
            ApplyAfterClimate(
                sky,
                GameDevTV.RTS.Environment.ClimateVisualStages.SkyZenith(sky),
                GameDevTV.RTS.Environment.ClimateVisualStages.SkyHorizon(sky),
                GameDevTV.RTS.Environment.ClimateVisualStages.SkySunset(sky));
        }

        static void ApplySun(float elevationDeg, float yawDeg, float dayFactor)
        {
            Light sun = RenderSettings.sun;
            if (sun == null || sun.type != LightType.Directional)
            {
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
                {
                    if (l == null || l.type != LightType.Directional) continue;
                    sun = l;
                    break;
                }
            }
            if (sun == null) return;

            float elevRad = elevationDeg * Mathf.Deg2Rad;
            float yawRad = yawDeg * Mathf.Deg2Rad;
            // Direction toward the sun in the sky (y up).
            Vector3 toSun = new Vector3(
                Mathf.Sin(yawRad) * Mathf.Cos(elevRad),
                Mathf.Sin(elevRad),
                Mathf.Cos(yawRad) * Mathf.Cos(elevRad));
            if (toSun.sqrMagnitude < 1e-6f) toSun = Vector3.up;
            sun.transform.rotation = Quaternion.LookRotation(-toSun.normalized);
            RenderSettings.sun = sun;

            float intensity = BaseSunIntensity * Mathf.Lerp(0.05f, 1f, dayFactor);
            if (elevationDeg < -2f) intensity = Mathf.Min(intensity, BaseSunIntensity * 0.08f);
            sun.intensity = intensity;
            sun.enabled = true;
        }

        static void ApplyAmbientAndSky(float skyProgress, Color zenith, Color horizon, Color sunset, float dayFactor, float duskWarm)
        {
            Color nightZenith = new Color(0.05f, 0.06f, 0.14f);
            Color nightHorizon = new Color(0.07f, 0.08f, 0.16f);
            Color nightGround = new Color(0.04f, 0.04f, 0.07f);

            float ambMul = Mathf.Lerp(0.28f, 1f, dayFactor);
            Color skyA = Color.Lerp(nightZenith, RenderSettings.ambientSkyColor, dayFactor) * ambMul;
            Color eqA = Color.Lerp(nightHorizon, RenderSettings.ambientEquatorColor, dayFactor) * ambMul;
            Color grA = Color.Lerp(nightGround, RenderSettings.ambientGroundColor, dayFactor) * ambMul;
            if (duskWarm > 0.01f)
            {
                eqA = Color.Lerp(eqA, sunset, duskWarm * 0.5f);
                skyA = Color.Lerp(skyA, Color.Lerp(skyA, sunset, 0.35f), duskWarm * 0.35f);
            }

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = skyA;
            RenderSettings.ambientEquatorColor = eqA;
            RenderSettings.ambientGroundColor = grA;

            Color z = Color.Lerp(nightZenith, zenith, Mathf.Lerp(0.35f, 1f, dayFactor));
            Color h = Color.Lerp(nightHorizon, horizon, Mathf.Lerp(0.4f, 1f, dayFactor));
            if (duskWarm > 0.01f) h = Color.Lerp(h, sunset, duskWarm * 0.55f);
            RenderSettings.fogColor = h;

            GameDevTV.RTS.Environment.ClimateVisualStages.ApplyRuntimeSkybox(skyProgress, z, h, sunset);
            var mat = RenderSettings.skybox;
            if (mat != null && mat.HasProperty("_Exposure"))
            {
                float baseExp = Mathf.Lerp(1.05f, 1.22f, Mathf.Clamp01(skyProgress));
                mat.SetFloat("_Exposure", baseExp * Mathf.Lerp(0.32f, 1f, dayFactor));
            }
        }
    }
}
