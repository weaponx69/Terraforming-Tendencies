using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Stronger day/night driven by the real-time colony clock (<see cref="MainGameTimeLapse.HourOfDay"/>).
    /// Climate still owns barren→blue colours; this multiplies brightness, rotates the sun, warms dusk, and
    /// drives camp-lamp brightness so night stays playable.
    /// PK 'Real sun' (t271u): a real sun. It rises in the east, arcs over the colony (peak below zenith so noon
    /// still throws shadows) and sets in the west, with a crisp sun disc in the sky (ClimateSkybox); at 10x-1000x the sun
    /// and the shadows sweep faster, so the speed-up reads on screen.
    /// </summary>
    public static class MainGameDayNight
    {
        public const float MidnightDayFactor = 0.22f;
        public const float NoonDayFactor = 1f;
        public const float BaseSunIntensity = 1.05f;
        public const float StormDayMul = 0.65f;
        /// <summary>Highest sun of the day (degrees). Below 90 so buildings keep a noon shadow.</summary>
        public const float NoonElevationDeg = 68f;

        public static float LastDayFactor { get; private set; } = 1f;
        /// <summary>Optional Play-mode QA override for hour of day (-1 = follow live clock).</summary>
        public static float DebugHourOverride = -1f;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetDayNightStatics() { DebugHourOverride = -1f; StormBlend = 0f; lastStormTick = -1f; haveBaseAmbient = false; baseFogEnd = -1f; }

        // Next-sprint backlog (Brian t419u): the dust storm is visible. StormBlend eases 0..1 on real time so the
        // amber haze, dimmer sun and closer fog ramp in when the storm hits and clear when it ends. Every value is a
        // lerp from the climate look, so at 0 the Barren..Living climate look is restored exactly.
        public static float StormBlend { get; private set; }
        public const float StormRampInSeconds = 4f;
        public const float StormRampOutSeconds = 6f;
        public const float StormFogStart = 6f;
        public const float StormFogEnd = 170f;
        /// <summary>Extra sun dimming in a full storm on top of StormDayMul (the disc is a dull smudge behind the dust).</summary>
        public const float StormSunExtraMul = 0.75f;
        static readonly Color StormDust = new Color(0.70f, 0.47f, 0.30f);
        static readonly Color StormSunColor = new Color(1f, 0.70f, 0.42f);
        static float lastStormTick = -1f;
        static float baseFogStart = -1f, baseFogEnd = -1f;

        static float UpdateStormBlend(bool storm)
        {
            float now = Time.unscaledTime;
            float dt = lastStormTick < 0f ? 0f : Mathf.Clamp(now - lastStormTick, 0f, 0.25f);
            lastStormTick = now;
            float rate = 1f / (storm ? StormRampInSeconds : StormRampOutSeconds);
            StormBlend = Mathf.MoveTowards(StormBlend, storm ? 1f : 0f, rate * dt);
            return StormBlend;
        }
        public static float LastDuskWarm { get; private set; }
        public static float LastSunElevation { get; private set; }
        public static float LastSunYaw { get; private set; }

        /// <summary>Hour → dayFactor (1 noon, ~0.22 midnight), dusk warm (0–1), sun elevation degrees, yaw degrees.</summary>
        public static void Evaluate(float hourOfDay, out float dayFactor, out float duskWarm, out float elevationDeg, out float yawDeg)
        {
            float hour = Mathf.Repeat(hourOfDay, 24f);
            // Elevation: 0° at 06:00 / 18:00, NoonElevationDeg at noon, −90° at midnight.
            float elevNorm = Mathf.Sin((hour - 6f) / 12f * Mathf.PI);
            elevationDeg = elevNorm * (elevNorm >= 0f ? NoonElevationDeg : 90f);
            // Azimuth: due east (+x) at 06:00, north (+z, behind the default camera) at noon, due west at 18:00,
            // so morning shadows fall west, noon shadows run away from the camera, evening shadows fall east.
            yawDeg = Mathf.Repeat(90f - (hour - 6f) / 12f * 180f, 360f);

            float day01 = Mathf.SmoothStep(0f, 1f, elevNorm * 0.5f + 0.5f);
            dayFactor = Mathf.Lerp(MidnightDayFactor, NoonDayFactor, day01);

            // Warm bloom near sunrise/sunset while the sun is near the horizon.
            float nearHorizon = 1f - Mathf.Clamp01(Mathf.Abs(elevNorm) / 0.45f);
            duskWarm = nearHorizon * nearHorizon;
        }

        /// <summary>After climate paints base sky/ambient, fold in the clock and dust-storm darkening.</summary>
        static Color baseAmbSky, baseAmbEq, baseAmbGround;
        static bool haveBaseAmbient;

        public static void ApplyAfterClimate(float skyProgress, Color zenith, Color horizon, Color sunset)
            => ApplyAfterClimate(skyProgress, zenith, horizon, sunset, climateJustPainted: true);

        static void ApplyAfterClimate(float skyProgress, Color zenith, Color horizon, Color sunset, bool climateJustPainted)
        {
            if (!MainGameController.IsActive) return;
            // Climate paints the base ambient only when the planet look changes; the per-frame tick must not
            // fold the night into last frame's already-darkened ambient (it used to collapse to black by afternoon).
            if (climateJustPainted || !haveBaseAmbient)
            {
                baseAmbSky = RenderSettings.ambientSkyColor;
                baseAmbEq = RenderSettings.ambientEquatorColor;
                baseAmbGround = RenderSettings.ambientGroundColor;
                haveBaseAmbient = true;
            }
            if (climateJustPainted || baseFogEnd < 0f)
            {
                baseFogStart = RenderSettings.fogStartDistance;
                baseFogEnd = RenderSettings.fogEndDistance;
            }

            float hour = 8f;
            bool storm = false;
            var clock = MainGameTimeLapse.Instance;
            if (clock != null) hour = clock.HourOfDay;
            if (DebugHourOverride >= 0f) hour = DebugHourOverride;
            var colony = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (colony != null) storm = colony.DustStormActive;

            Evaluate(hour, out float dayFactor, out float duskWarm, out float elev, out float yaw);
            float stormW = UpdateStormBlend(storm);
            dayFactor *= Mathf.Lerp(1f, StormDayMul, stormW);

            LastDayFactor = dayFactor;
            LastDuskWarm = duskWarm;
            LastSunElevation = elev;
            LastSunYaw = yaw;

            ApplySun(elev, yaw, dayFactor, duskWarm, stormW);
            ApplyAmbientAndSky(skyProgress, zenith, horizon, sunset, dayFactor, duskWarm, stormW);
            MainGameHdrpAtmosphere.Apply(skyProgress, zenith, horizon, sunset, dayFactor, duskWarm, stormW);
            MainGameCampLights.SetNightBrightness(1f - dayFactor);
            MainGameOrganicDistrictVisuals.SetNightBrightness(1f - dayFactor);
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
                GameDevTV.RTS.Environment.ClimateVisualStages.SkySunset(sky),
                climateJustPainted: false);
        }

        static Light FindSunLight()
        {
            Light sun = RenderSettings.sun;
            if (sun != null && sun.type == LightType.Directional) return sun;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
            {
                if (l == null || l.type != LightType.Directional) continue;
                return l;
            }
            return null;
        }

        /// <summary>Direction toward the sun in the sky (y up) for an elevation / azimuth in degrees.</summary>
        public static Vector3 SunDirection(float elevationDeg, float yawDeg)
        {
            float elevRad = elevationDeg * Mathf.Deg2Rad;
            float yawRad = yawDeg * Mathf.Deg2Rad;
            var toSun = new Vector3(
                Mathf.Sin(yawRad) * Mathf.Cos(elevRad),
                Mathf.Sin(elevRad),
                Mathf.Cos(yawRad) * Mathf.Cos(elevRad));
            return toSun.sqrMagnitude < 1e-6f ? Vector3.up : toSun.normalized;
        }

        /// <summary>Sun light 0..1 from elevation: full above ~12°, fades through the horizon, off below −4°.</summary>
        public static float SunVisibility(float elevationDeg) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-4f, 12f, elevationDeg));

        static void ApplySun(float elevationDeg, float yawDeg, float dayFactor, float duskWarm, float storm)
        {
            Light sun = FindSunLight();
            if (sun == null) return;

            Vector3 toSun = SunDirection(elevationDeg, yawDeg);
            sun.transform.rotation = Quaternion.LookRotation(-toSun);
            RenderSettings.sun = sun;

            float vis = SunVisibility(elevationDeg);
            float intensity = BaseSunIntensity * Mathf.Lerp(0.0f, 1.1f, vis) * Mathf.Lerp(1f, StormDayMul * StormSunExtraMul, storm);
            // HDRP Directional Lights use physical Lux (Mars noon ~55,000 lux paired with EV100 13.85 ACES).
            bool isHdrp = sun.TryGetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>(out _);
            sun.intensity = isHdrp ? intensity * 55000f : intensity;
            sun.enabled = intensity > 0.002f;
            // Mars daylight is warm butterscotch-terracotta; it shifts deeper amber near the horizon and during storms.
            Color noonCol = new Color(1f, 0.90f, 0.77f);
            Color lowCol = new Color(1f, 0.64f, 0.40f);
            sun.color = Color.Lerp(Color.Lerp(noonCol, lowCol, Mathf.Clamp01(duskWarm * 1.1f)), StormSunColor, storm * 0.75f);
            if (sun.shadows == LightShadows.None) sun.shadows = LightShadows.Soft;
            sun.shadowStrength = Mathf.Lerp(0.92f, 0.42f, storm);

        }

        static void ApplyAmbientAndSky(float skyProgress, Color zenith, Color horizon, Color sunset, float dayFactor, float duskWarm, float storm)
        {
            Color nightZenith = new Color(0.05f, 0.06f, 0.14f);
            Color nightHorizon = new Color(0.07f, 0.08f, 0.16f);
            Color nightGround = new Color(0.04f, 0.04f, 0.07f);
            // Night ambient: cool and dim but readable (starlight + Phobos), never black.
            Color nightAmbSky = new Color(0.20f, 0.22f, 0.34f);
            Color nightAmbEq = new Color(0.17f, 0.17f, 0.26f);
            Color nightAmbGround = new Color(0.10f, 0.09f, 0.12f);

            float ambMul = Mathf.Lerp(0.75f, 1f, dayFactor);
            Color skyA = Color.Lerp(nightAmbSky, baseAmbSky, dayFactor) * ambMul;
            Color eqA = Color.Lerp(nightAmbEq, baseAmbEq, dayFactor) * ambMul;
            Color grA = Color.Lerp(nightAmbGround, baseAmbGround, dayFactor) * ambMul;
            if (duskWarm > 0.01f)
            {
                eqA = Color.Lerp(eqA, sunset, duskWarm * 0.5f);
                skyA = Color.Lerp(skyA, Color.Lerp(skyA, sunset, 0.35f), duskWarm * 0.35f);
            }

            if (storm > 0.001f)
            {
                // Dust scatters the light: a warm ochre fill from every side, flatter shadows.
                Color stormAmb = StormDust * Mathf.Lerp(0.5f, 0.95f, dayFactor);
                skyA = Color.Lerp(skyA, stormAmb, storm * 0.55f);
                eqA = Color.Lerp(eqA, stormAmb, storm * 0.6f);
                grA = Color.Lerp(grA, stormAmb * 0.6f, storm * 0.4f);
            }

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = skyA;
            RenderSettings.ambientEquatorColor = eqA;
            RenderSettings.ambientGroundColor = grA;

            Color z = Color.Lerp(nightZenith, zenith, Mathf.Lerp(0.35f, 1f, dayFactor));
            Color h = Color.Lerp(nightHorizon, horizon, Mathf.Lerp(0.4f, 1f, dayFactor));
            if (duskWarm > 0.01f) h = Color.Lerp(h, sunset, duskWarm * 0.55f);
            if (storm > 0.001f)
            {
                Color dust = StormDust * Mathf.Lerp(0.45f, 1f, dayFactor);
                h = Color.Lerp(h, dust, storm * 0.85f);
                z = Color.Lerp(z, dust * 0.88f, storm * 0.75f);
            }
            RenderSettings.fogColor = h;
            if (baseFogEnd > 0f)
            {
                // HGW-189: keep outdoor dust-storm fog out of enclosed 1st-person interiors.
                bool indoor = MainGameSpectate.IsInsideEnclosedInterior;
                RenderSettings.fogStartDistance = indoor ? Mathf.Max(baseFogStart, 80f) : Mathf.Lerp(baseFogStart, StormFogStart, storm);
                RenderSettings.fogEndDistance = indoor ? Mathf.Max(baseFogEnd, 400f) : Mathf.Lerp(baseFogEnd, StormFogEnd, storm);
            }

            GameDevTV.RTS.Environment.ClimateVisualStages.ApplyRuntimeSkybox(skyProgress, z, h, sunset);
            var mat = RenderSettings.skybox;
            if (mat != null && mat.HasProperty("_Exposure"))
            {
                float baseExp = Mathf.Lerp(1.05f, 1.22f, Mathf.Clamp01(skyProgress));
                mat.SetFloat("_Exposure", baseExp * Mathf.Lerp(0.32f, 1f, dayFactor));
            }
        }
    }

    /// <summary>
    /// Runtime HDRP Global Volume driving ACES tonemapping, physically balanced midday/night/storm exposure,
    /// Martian-to-living GradientSky ambient lighting, and smooth exponential HDRP fog (including dust-storm haze).
    /// Prevents washed-out midday terrain under physical Lux sun intensities without modifying scene assets on disk.
    /// </summary>
    public static class MainGameHdrpAtmosphere
    {
        static GameObject volumeGo;
        static Volume volume;
        static VolumeProfile profile;
        static VisualEnvironment visualEnv;
        static GradientSky gradientSky;
        static Exposure exposure;
        static Tonemapping tonemapping;
        static ColorAdjustments colorAdj;
        static Fog fog;

        static readonly Color StormFogColor = new Color(0.68f, 0.43f, 0.26f, 1f);
        static readonly Color ClearMarsFogColor = new Color(0.76f, 0.56f, 0.44f, 1f);
        static readonly Color LivingFogColor = new Color(0.62f, 0.76f, 0.90f, 1f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            volumeGo = null;
            volume = null;
            profile = null;
            visualEnv = null;
            gradientSky = null;
            exposure = null;
            tonemapping = null;
            colorAdj = null;
            fog = null;
        }

        public static void EnsureVolume()
        {
            if (volumeGo != null && volume != null && profile != null) return;

            volumeGo = new GameObject("MainGame HDRP Atmosphere Volume");
            Object.DontDestroyOnLoad(volumeGo);
            volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 50f;
            volume.weight = 1f;

            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "MainGame HDRP Mars Profile (Runtime)";
            profile.hideFlags = HideFlags.HideAndDontSave;
            volume.sharedProfile = profile;

            visualEnv = profile.Add<VisualEnvironment>(true);
            visualEnv.skyType.Override((int)SkyType.Gradient);
            visualEnv.skyAmbientMode.Override(SkyAmbientMode.Dynamic);

            gradientSky = profile.Add<GradientSky>(true);
            gradientSky.skyIntensityMode.Override(SkyIntensityMode.Lux);
            gradientSky.desiredLuxValue.Override(9000f);
            gradientSky.gradientDiffusion.Override(0.85f);

            exposure = profile.Add<Exposure>(true);
            exposure.mode.Override(ExposureMode.Fixed);
            exposure.fixedExposure.Override(13.85f);

            tonemapping = profile.Add<Tonemapping>(true);
            tonemapping.mode.Override(TonemappingMode.ACES);

            colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.postExposure.Override(0f);
            colorAdj.contrast.Override(12f);
            colorAdj.saturation.Override(8f);

            fog = profile.Add<Fog>(true);
            fog.enabled.Override(true);
            fog.colorMode.Override(FogColorMode.ConstantColor);
            fog.color.Override(ClearMarsFogColor);
            fog.meanFreePath.Override(520f);
            fog.baseHeight.Override(-15f);
            fog.maximumHeight.Override(180f);
            fog.maxFogDistance.Override(4000f);
            fog.anisotropy.Override(0.35f);

            // HGW-430: ground the custom Blender buildings so they read as solid, heavy cast pieces.
            // Default SSAO only darkens indirect light (directLightingStrength 0), so sunlit contact
            // points and creases stayed flat. Micro shadows are off by default.
            var ao = profile.Add<ScreenSpaceAmbientOcclusion>(true);
            ao.intensity.Override(1.6f);
            ao.directLightingStrength.Override(0.85f);
            ao.radius.Override(1.2f);
            ao.specularOcclusion.Override(0.8f);

            var contact = profile.Add<ContactShadows>(true);
            contact.enable.Override(true);
            contact.length.Override(0.25f);
            contact.opacity.Override(1f);
            contact.maxDistance.Override(120f);
            contact.fadeDistance.Override(20f);

            var micro = profile.Add<MicroShadowing>(true);
            micro.enable.Override(true);
            micro.opacity.Override(0.8f);
        }

        public static void Apply(
            float skyProgress,
            Color zenith,
            Color horizon,
            Color sunset,
            float dayFactor,
            float duskWarm,
            float stormBlend)
        {
            if (!Application.isPlaying) return;
            EnsureVolume();

            float day01 = Mathf.Clamp01((dayFactor - MainGameDayNight.MidnightDayFactor)
                / Mathf.Max(0.01f, MainGameDayNight.NoonDayFactor - MainGameDayNight.MidnightDayFactor));
            float storm = Mathf.Clamp01(stormBlend);
            float skyP = Mathf.Clamp01(skyProgress);

            float targetEv = Mathf.Lerp(10.55f, 13.85f, Mathf.Pow(day01, 0.72f));
            targetEv -= storm * 0.95f;
            exposure.fixedExposure.Override(targetEv);

            colorAdj.contrast.Override(Mathf.Lerp(16f, 6f, storm)); // HGW-430: denser midtone contrast (was 10)
            colorAdj.saturation.Override(Mathf.Lerp(-8f, -14f, storm));

            Color nightTop = new Color(0.04f, 0.05f, 0.12f);
            Color nightMid = new Color(0.06f, 0.07f, 0.14f);
            Color nightBot = new Color(0.03f, 0.03f, 0.05f);
            Color groundCol = Color.Lerp(new Color(0.38f, 0.22f, 0.14f), new Color(0.18f, 0.30f, 0.15f), skyP);

            Color topCol = Color.Lerp(nightTop, zenith, dayFactor);
            Color midCol = Color.Lerp(nightMid, horizon, dayFactor);
            Color botCol = Color.Lerp(nightBot, groundCol, dayFactor);
            if (duskWarm > 0.01f)
                midCol = Color.Lerp(midCol, sunset, duskWarm * 0.45f);
            if (storm > 0.001f)
            {
                Color stormSky = StormFogColor * Mathf.Lerp(0.45f, 0.92f, dayFactor);
                topCol = Color.Lerp(topCol, stormSky * 0.85f, storm * 0.78f);
                midCol = Color.Lerp(midCol, stormSky, storm * 0.88f);
                botCol = Color.Lerp(botCol, stormSky * 0.65f, storm * 0.70f);
            }

            gradientSky.top.Override(topCol);
            gradientSky.middle.Override(midCol);
            gradientSky.bottom.Override(botCol);
            float skyLux = Mathf.Lerp(1100f, 9200f, day01) * Mathf.Lerp(1f, 0.62f, storm);
            gradientSky.desiredLuxValue.Override(skyLux);

            float camGroundY = 0f;
            var cam = Camera.main;
            if (cam != null) camGroundY = GameDevTV.RTS.Player.ColonyTileGrid.SampleGroundY(cam.transform.position);

            Color baseFog = Color.Lerp(ClearMarsFogColor, LivingFogColor, skyP);
            if (duskWarm > 0.01f) baseFog = Color.Lerp(baseFog, sunset, duskWarm * 0.35f);
            baseFog = Color.Lerp(nightMid, baseFog, dayFactor);
            Color fogCol = Color.Lerp(baseFog, StormFogColor * Mathf.Lerp(0.42f, 0.95f, dayFactor), storm);

            fog.color.Override(fogCol);
            fog.meanFreePath.Override(Mathf.Lerp(540f, 54f, storm * storm * (3f - 2f * storm)));
            fog.baseHeight.Override(camGroundY - 12f);
            fog.maximumHeight.Override(camGroundY + Mathf.Lerp(160f, 340f, storm));
            fog.anisotropy.Override(Mathf.Lerp(0.32f, 0.64f, storm));
        }
    }

}
