using System;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.Environment
{
    /// <summary>
    /// Visual climate stages — ground tint, fog, and ambient sky from Colony Habitability
    /// (climate-tagged tiles), not from Supplies Temp/Atmos/Water win deltas.
    /// </summary>
    public class ClimateVisualStages : MonoBehaviour
    {
        public enum Stage
        {
            Barren = 0,
            Thaw = 1,
            Wet = 2,
            Living = 3
        }

        public static ClimateVisualStages Instance { get; private set; }

        public static event Action<Stage, float> OnStageChanged;

        /// <summary>Main-game terraform chapter (PK item 18): planet look 0–1 from temperature, water and plants; −1 = off.</summary>
        public static float PlanetLookOverride = -1f;

        /// <summary>Sky pass: last zenith colour applied to the runtime skybox (for checks and shots).</summary>
        public static Color LastSkyZenith { get; private set; } = SkyZenith(0f);
        public static float LastSkyProgress { get; private set; }

        static Material runtimeSky;
        static Shader climateSkyShader;
        static Shader proceduralSkyShader;

        [Header("Smoothing")]
        [SerializeField] private float lerpSpeed = 0.65f;
        [SerializeField] private float applyEpsilon = 0.002f;

        [Header("Stage thresholds (lookProgress)")]
        [SerializeField] private float thawAt = 0.33f;
        [SerializeField] private float wetAt = 0.66f;
        [SerializeField] private float livingAt = 0.999f;

        [Header("Atmosphere (fog / ambient)")]
        [SerializeField] private bool driveFogAndAmbient = true;
        [Tooltip("Exponential fog reads as a thick haze when zoomed out — keep these very low.")]
        [SerializeField] private float barrenFogDensity = 0.0035f;
        [SerializeField] private float livingFogDensity = 0.0012f;
        [SerializeField] private bool useLinearFog = true;
        [SerializeField] private float linearFogStart = 220f;
        [SerializeField] private float linearFogEnd = 1100f;

        // Gradient low / mid / high + albedo tint multiplier per stage.
        private static readonly Color BarrenLow = new Color(0.55f, 0.25f, 0.15f);
        private static readonly Color BarrenMid = new Color(0.65f, 0.35f, 0.20f);
        private static readonly Color BarrenHigh = new Color(0.75f, 0.45f, 0.25f);
        private static readonly Color BarrenTint = Color.white;

        private static readonly Color ThawLow = new Color(0.52f, 0.32f, 0.18f);
        private static readonly Color ThawMid = new Color(0.62f, 0.42f, 0.28f);
        private static readonly Color ThawHigh = new Color(0.72f, 0.52f, 0.35f);
        private static readonly Color ThawTint = new Color(1.00f, 0.92f, 0.82f);

        private static readonly Color WetLow = new Color(0.35f, 0.38f, 0.22f);
        private static readonly Color WetMid = new Color(0.42f, 0.48f, 0.28f);
        private static readonly Color WetHigh = new Color(0.50f, 0.55f, 0.32f);
        private static readonly Color WetTint = new Color(0.85f, 0.95f, 0.80f);

        private static readonly Color LivingLow = new Color(0.22f, 0.42f, 0.18f);
        private static readonly Color LivingMid = new Color(0.28f, 0.55f, 0.22f);
        private static readonly Color LivingHigh = new Color(0.35f, 0.65f, 0.28f);
        private static readonly Color LivingTint = new Color(0.75f, 1.00f, 0.75f);

        // Fog + ambient sky per stage (dusty red → clear blue-green).
        private static readonly Color BarrenFog = new Color(0.62f, 0.38f, 0.28f);
        private static readonly Color BarrenAmbient = new Color(0.45f, 0.32f, 0.28f);
        private static readonly Color ThawFog = new Color(0.55f, 0.42f, 0.35f);
        private static readonly Color ThawAmbient = new Color(0.52f, 0.45f, 0.40f);
        private static readonly Color WetFog = new Color(0.42f, 0.48f, 0.40f);
        private static readonly Color WetAmbient = new Color(0.48f, 0.55f, 0.50f);
        private static readonly Color LivingFog = new Color(0.55f, 0.68f, 0.72f);
        private static readonly Color LivingAmbient = new Color(0.55f, 0.70f, 0.78f);

        private float targetLookProgress;
        private float displayedLookProgress = -1f;
        private float lastAppliedProgress = -1f;
        private Stage currentStage = Stage.Barren;
        private bool appliedOnce;

        public float LookProgress => displayedLookProgress < 0f ? 0f : displayedLookProgress;
        public float TargetLookProgress => targetLookProgress;
        public Stage CurrentStage => currentStage;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureExists()
        {
            if (GameDevTV.RTS.Utilities.TTFastBoot.InBootScene) return; // web fast boot: the Boot title scene runs no game helpers (replayed when MainGame loads)
            if (Instance != null) return;
            var go = new GameObject(nameof(ClimateVisualStages));
            go.AddComponent<ClimateVisualStages>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
        }

        private void OnEnable()
        {
            GenerationManager.OnGenerationStarted += HandleGenerationStarted;
            PlanetGenerator.OnPlanetGenerated += HandlePlanetGenerated;
            ColonyActManager.OnActStateChanged += HandleActStateChanged;
        }

        private void OnDisable()
        {
            GenerationManager.OnGenerationStarted -= HandleGenerationStarted;
            PlanetGenerator.OnPlanetGenerated -= HandlePlanetGenerated;
            ColonyActManager.OnActStateChanged -= HandleActStateChanged;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            RecalculateTarget();
            displayedLookProgress = targetLookProgress;
            ApplyGroundForProgress(displayedLookProgress, force: true);
        }

        private void Update()
        {
            if (Mathf.Abs(displayedLookProgress - targetLookProgress) <= applyEpsilon)
            {
                if (!appliedOnce || Mathf.Abs(lastAppliedProgress - targetLookProgress) > applyEpsilon)
                {
                    displayedLookProgress = targetLookProgress;
                    ApplyGroundForProgress(displayedLookProgress, force: true);
                }
                return;
            }

            displayedLookProgress = Mathf.MoveTowards(
                displayedLookProgress < 0f ? targetLookProgress : displayedLookProgress,
                targetLookProgress,
                lerpSpeed * Time.unscaledDeltaTime);

            // Rebuild the 256px gradient at most ~10 Hz while lerping.
            if (Mathf.Abs(displayedLookProgress - lastAppliedProgress) >= 0.02f || !appliedOnce)
            {
                ApplyGroundForProgress(displayedLookProgress, force: false);
            }
        }

        private void HandleActStateChanged() => RecalculateTarget();

        private void HandleGenerationStarted(int current, int max) => RecalculateTarget();

        private void HandlePlanetGenerated()
        {
            RecalculateTarget();
            displayedLookProgress = targetLookProgress;
            ApplyGroundForProgress(displayedLookProgress, force: true);
        }

        /// <summary>Called when Habitability changes from ColonyActManager tile grants.</summary>
        public void NotifyHabitabilityChanged() => RecalculateTarget();

        /// <summary>Look progress from cumulative Habitability (climate-tagged tiles).</summary>
        public void RecalculateTarget()
        {
            if (PlanetLookOverride >= 0f)
                targetLookProgress = Mathf.Clamp01(PlanetLookOverride);
            else if (ColonyActManager.Instance != null)
                targetLookProgress = ColonyActManager.Instance.HabitabilityProgress;
            else
                targetLookProgress = 0f;
        }

        public Stage StageForProgress(float progress)
        {
            if (progress >= livingAt) return Stage.Living;
            if (progress >= wetAt) return Stage.Wet;
            if (progress >= thawAt) return Stage.Thaw;
            return Stage.Barren;
        }

        private void ApplyGroundForProgress(float progress, bool force)
        {
            Stage stage = StageForProgress(progress);

            GetStagePalette(stage, out Color lowA, out Color midA, out Color highA, out Color tintA);
            Stage next = stage < Stage.Living ? stage + 1 : Stage.Living;
            GetStagePalette(next, out Color lowB, out Color midB, out Color highB, out Color tintB);

            float blend = StageBlend(progress, stage);
            Color low = Color.Lerp(lowA, lowB, blend);
            Color mid = Color.Lerp(midA, midB, blend);
            Color high = Color.Lerp(highA, highB, blend);
            Color tint = Color.Lerp(tintA, tintB, blend);

            if (PlanetGenerator.Instance != null
                && PlanetGenerator.Instance.Config != null
                && PlanetGenerator.Instance.Config.AlbedoMap != null)
            {
                // Photo / DEM surface planets keep authored albedo; skip climate gradient swap.
            }
            else if (PlanetGenerator.Instance != null)
            {
                PlanetGenerator.Instance.ApplyClimateGroundPalette(low, mid, high, tint);
            }

            ApplyAtmosphereForProgress(progress, stage, next, blend);

            lastAppliedProgress = progress;

            if (stage != currentStage || !appliedOnce)
            {
                currentStage = stage;
                appliedOnce = true;
                OnStageChanged?.Invoke(currentStage, progress);
                Debug.Log($"[ClimateVisualStages] Stage={currentStage} look={progress:P0} (target={targetLookProgress:P0})");
            }
            else
            {
                appliedOnce = true;
            }
        }

        private void ApplyAtmosphereForProgress(float progress, Stage stage, Stage next, float blend)
        {
            if (!driveFogAndAmbient) return;

            // Tactical MainGame: full-screen dust fog + desaturated volume reads as a white/grey void when zoomed.
            if (GameDevTV.RTS.MainGame.MainGameController.IsActive)
            {
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
                // PK item 18 phase 6 + sky pass: light, fog and a runtime skybox go from dusty Mars to a clear blue sky.
                float live = PlanetLookOverride >= 0f ? Mathf.Clamp01(progress) : 0f;
                float air01 = 0f, water01 = 0f;
                var colony = GameDevTV.RTS.MainGame.MainGameController.Instance != null
                    ? GameDevTV.RTS.MainGame.MainGameController.Instance.Colony : null;
                if (colony != null)
                {
                    air01 = Mathf.Clamp01(colony.PlanetAtmosphere);
                    water01 = Mathf.Clamp01(colony.PlanetWater / GameDevTV.RTS.MainGame.MainGameWorksData.WinWater);
                }
                float sky = SkyProgress(live, air01, water01);
                Color zenith = SkyZenith(sky);
                Color horizon = SkyHorizon(sky);
                Color sunset = SkySunset(sky);
                // Distant haze matches the sky so the horizon isn't a grey cut. Start stays far at low look so a zoomed-out view doesn't become a dust wall.
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogColor = horizon;
                RenderSettings.fogStartDistance = Mathf.Lerp(280f, 40f, sky);
                RenderSettings.fogEndDistance = Mathf.Lerp(1100f, 220f, sky);
                // Warm the barren ambient (the old 0.55/0.52/0.48 read as grey) and carry it to a blue sky at the win.
                // Mars reference pass: sky fill a touch rosier, horizon fill warm rust, bounce from the ground a deeper
                // rust-umber so shadows in the gullies read rich instead of grey.
                RenderSettings.ambientSkyColor = Color.Lerp(new Color(0.68f, 0.56f, 0.50f), new Color(0.42f, 0.62f, 0.92f), sky);
                RenderSettings.ambientEquatorColor = Color.Lerp(new Color(0.62f, 0.42f, 0.29f), new Color(0.50f, 0.68f, 0.58f), sky);
                RenderSettings.ambientGroundColor = Color.Lerp(new Color(0.36f, 0.21f, 0.13f), new Color(0.24f, 0.38f, 0.20f), sky);
                ApplyRuntimeSkybox(sky, zenith, horizon, sunset);
                // Day/night multiplies brightness and moves the sun; climate still owns barren→blue.
                GameDevTV.RTS.MainGame.MainGameDayNight.ApplyAfterClimate(sky, zenith, horizon, sunset);
                return;
            }

            GetStageAtmosphere(stage, out Color fogA, out Color ambientA);
            GetStageAtmosphere(next, out Color fogB, out Color ambientB);

            Color fog = Color.Lerp(fogA, fogB, blend);
            Color ambient = Color.Lerp(ambientA, ambientB, blend);
            float density = Mathf.Lerp(barrenFogDensity, livingFogDensity, Mathf.Clamp01(progress));

            RenderSettings.fog = true;
            RenderSettings.fogColor = fog;
            if (useLinearFog)
            {
                // Linear fog stays readable when zoomed out; Exp² turned into a dust wall.
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogStartDistance = linearFogStart;
                RenderSettings.fogEndDistance = Mathf.Lerp(linearFogEnd * 0.85f, linearFogEnd, Mathf.Clamp01(progress));
            }
            else
            {
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogDensity = density;
            }

            // Flat ambient (typical scene AmbientMode) — sky / ambientLight carry the tint.
            RenderSettings.ambientSkyColor = ambient;
            if (RenderSettings.ambientMode == UnityEngine.Rendering.AmbientMode.Trilight
                || RenderSettings.ambientMode == UnityEngine.Rendering.AmbientMode.Flat)
            {
                RenderSettings.ambientLight = ambient;
            }
        }


        /// <summary>
        /// Sky pass: 0 dusty Mars … 1 clear blue. Planet look is the main driver; thicker air and standing water pull it along.
        /// </summary>
        public static float SkyProgress(float look, float air01, float water01) =>
            Mathf.Clamp01(Mathf.Clamp01(look) * 0.70f + Mathf.Clamp01(air01) * 0.18f + Mathf.Clamp01(water01) * 0.12f);

        /// <summary>
        /// Zenith colour. Brian's Mars reference (t419u sprint, 2026-12-11): a soft pale dusty blue overhead above a
        /// dusty-rose horizon. Then a cleaner pale blue, pale blue, and a clear Earth blue at the win.
        /// </summary>
        public static Color SkyZenith(float progress)
        {
            progress = Mathf.Clamp01(progress);
            var barren = new Color(0.55f, 0.65f, 0.82f);   // pale dusty blue (reference photo)
            var haze = new Color(0.60f, 0.69f, 0.84f);     // cleaner pale blue
            var pale = new Color(0.58f, 0.74f, 0.90f);     // pale blue
            var clear = new Color(0.22f, 0.50f, 0.88f);    // clear Earth-like blue
            if (progress < 0.33f) return Color.Lerp(barren, haze, progress / 0.33f);
            if (progress < 0.66f) return Color.Lerp(haze, pale, (progress - 0.33f) / 0.33f);
            return Color.Lerp(pale, clear, (progress - 0.66f) / 0.34f);
        }

        public static Color SkyHorizon(float progress)
        {
            progress = Mathf.Clamp01(progress);
            // Reference photo: a soft dusty-rose / peach band at the horizon fading up into the pale blue; later pale cyan.
            var barren = new Color(0.92f, 0.66f, 0.58f);
            var haze = new Color(0.86f, 0.68f, 0.64f);
            var pale = new Color(0.70f, 0.82f, 0.92f);
            var clear = new Color(0.62f, 0.80f, 0.96f);
            if (progress < 0.33f) return Color.Lerp(barren, haze, progress / 0.33f);
            if (progress < 0.66f) return Color.Lerp(haze, pale, (progress - 0.33f) / 0.33f);
            return Color.Lerp(pale, clear, (progress - 0.66f) / 0.34f);
        }

        /// <summary>Bloom around the sun at the horizon: blue on barren Mars, warm on a living world.</summary>
        public static Color SkySunset(float progress)
        {
            progress = Mathf.Clamp01(progress);
            return Color.Lerp(new Color(0.45f, 0.62f, 0.88f), new Color(1f, 0.62f, 0.32f), progress);
        }

        /// <summary>
        /// Installs or updates a play-mode skybox instance (never mutates a material asset) and points cameras at it.
        /// </summary>
        public static void ApplyRuntimeSkybox(float progress, Color zenith, Color horizon, Color sunset)
        {
            LastSkyProgress = progress;
            LastSkyZenith = zenith;
            EnsureSkyMaterial();
            if (runtimeSky != null)
            {
                if (runtimeSky.HasProperty("_ZenithColor")) runtimeSky.SetColor("_ZenithColor", zenith);
                if (runtimeSky.HasProperty("_HorizonColor")) runtimeSky.SetColor("_HorizonColor", horizon);
                if (runtimeSky.HasProperty("_GroundColor"))
                    runtimeSky.SetColor("_GroundColor", Color.Lerp(new Color(0.42f, 0.25f, 0.16f), new Color(0.18f, 0.32f, 0.14f), progress));
                if (runtimeSky.HasProperty("_SunsetColor")) runtimeSky.SetColor("_SunsetColor", sunset);
                if (runtimeSky.HasProperty("_SunColor"))
                    runtimeSky.SetColor("_SunColor", Color.Lerp(new Color(1f, 0.92f, 0.72f), new Color(1f, 0.98f, 0.92f), progress));
                if (runtimeSky.HasProperty("_SunSize")) runtimeSky.SetFloat("_SunSize", Mathf.Lerp(0.045f, 0.032f, progress));
                if (runtimeSky.HasProperty("_SunsetSpread")) runtimeSky.SetFloat("_SunsetSpread", Mathf.Lerp(0.55f, 0.30f, progress));
                if (runtimeSky.HasProperty("_Exposure")) runtimeSky.SetFloat("_Exposure", Mathf.Lerp(1.05f, 1.22f, progress));
                if (runtimeSky.HasProperty("_SkyTint")) runtimeSky.SetColor("_SkyTint", zenith);
                if (runtimeSky.HasProperty("_AtmosphereThickness")) runtimeSky.SetFloat("_AtmosphereThickness", Mathf.Lerp(1.6f, 0.95f, progress));
                var sun = RenderSettings.sun;
                if (sun == null)
                {
                    foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                        if (l != null && l.type == LightType.Directional) { sun = l; break; }
                }
                if (sun != null && runtimeSky.HasProperty("_SunDir"))
                    runtimeSky.SetVector("_SunDir", -sun.transform.forward);
                RenderSettings.skybox = runtimeSky;
            }
            foreach (var cam in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
            {
                if (cam == null) continue;
                if (cam.clearFlags == CameraClearFlags.Depth || cam.clearFlags == CameraClearFlags.Nothing) continue;
                cam.clearFlags = CameraClearFlags.Skybox;
                cam.backgroundColor = zenith;
            }
        }

        static void EnsureSkyMaterial()
        {
            if (runtimeSky != null) return;
            if (climateSkyShader == null) climateSkyShader = Shader.Find("Hidden/TT/ClimateSkybox");
            if (proceduralSkyShader == null) proceduralSkyShader = Shader.Find("Skybox/Procedural");
            Shader sh = climateSkyShader != null ? climateSkyShader : proceduralSkyShader;
            if (sh == null)
            {
                Debug.LogWarning("[ClimateVisualStages] No skybox shader found; cameras will use a solid sky colour.");
                return;
            }
            runtimeSky = new Material(sh) { name = "TT Climate Sky (runtime)" };
            runtimeSky.hideFlags = HideFlags.HideAndDontSave;
        }

        private static void GetStageAtmosphere(Stage stage, out Color fog, out Color ambient)
        {
            switch (stage)
            {
                case Stage.Thaw:
                    fog = ThawFog; ambient = ThawAmbient;
                    break;
                case Stage.Wet:
                    fog = WetFog; ambient = WetAmbient;
                    break;
                case Stage.Living:
                    fog = LivingFog; ambient = LivingAmbient;
                    break;
                default:
                    fog = BarrenFog; ambient = BarrenAmbient;
                    break;
            }
        }

        private float StageBlend(float progress, Stage stage)
        {
            float start;
            float end;
            switch (stage)
            {
                case Stage.Barren:
                    start = 0f;
                    end = thawAt;
                    break;
                case Stage.Thaw:
                    start = thawAt;
                    end = wetAt;
                    break;
                case Stage.Wet:
                    start = wetAt;
                    end = livingAt;
                    break;
                default:
                    return 0f;
            }

            if (end <= start) return 0f;
            return Mathf.Clamp01((progress - start) / (end - start));
        }

        private static void GetStagePalette(Stage stage, out Color low, out Color mid, out Color high, out Color tint)
        {
            switch (stage)
            {
                case Stage.Thaw:
                    low = ThawLow; mid = ThawMid; high = ThawHigh; tint = ThawTint;
                    break;
                case Stage.Wet:
                    low = WetLow; mid = WetMid; high = WetHigh; tint = WetTint;
                    break;
                case Stage.Living:
                    low = LivingLow; mid = LivingMid; high = LivingHigh; tint = LivingTint;
                    break;
                default:
                    low = BarrenLow; mid = BarrenMid; high = BarrenHigh; tint = BarrenTint;
                    break;
            }
        }
    }
}
