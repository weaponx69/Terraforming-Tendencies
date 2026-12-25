using GameDevTV.RTS.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Wind-driven Martian dust storm visuals. While <see cref="MainGameDayNight.StormBlend"/> is up,
    /// three stretched wind-sheared layers ride with the camera's view of the ground:
    ///   1. Low-alpha wind-sheared horizontal dust sheets (anisotropic strata, zero round cottonball puffs)
    ///   2. Fast fine streaking dust haze across the colony
    ///   3. Grounded blowing grit skimming just above the regolith
    /// Works alongside the smooth HDRP exponential fog & dim ochre sun in MainGameHdrpAtmosphere / MainGameDayNight.
    /// </summary>
    public static class MainGameDustStormVisuals
    {
        public const int MaxStreaks = 750;
        public const int MaxSheets = 110;
        public const int MaxGrit = 420;
        static readonly Vector3 Wind = new Vector3(0.88f, 0f, 0.47f).normalized;

        // Warm Martian rust/terracotta/ochre dust palette (never opaque white/beige blobs).
        static readonly Color StreakColor = new Color(0.80f, 0.52f, 0.32f, 0.42f);
        static readonly Color StreakColorPale = new Color(0.88f, 0.64f, 0.44f, 0.28f);
        static readonly Color SheetColor = new Color(0.74f, 0.48f, 0.30f, 0.20f);
        static readonly Color SheetColorPale = new Color(0.84f, 0.58f, 0.39f, 0.13f);
        static readonly Color GritColor = new Color(0.58f, 0.31f, 0.17f, 0.44f);
        static readonly Color GritColorPale = new Color(0.72f, 0.42f, 0.24f, 0.28f);

        static GameObject root;
        static ParticleSystem streaks, sheets, grit;
        static Material streakMat, sheetMat, gritMat;
        static Texture2D streakTex, sheetTex;
        static float lastScale = -1f;

        /// <summary>True while any storm particle is on screen (for checks and screenshots).</summary>
        public static bool Visible => root != null && root.activeSelf;
        public static int LiveParticles =>
            (streaks != null ? streaks.particleCount : 0)
            + (sheets != null ? sheets.particleCount : 0)
            + (grit != null ? grit.particleCount : 0);

        public static void Tick()
        {
            float w = MainGameDayNight.StormBlend;
            var cam = Camera.main;
            if (!MainGameController.IsActive || cam == null || MainGameSpectate.IsInsideEnclosedInterior)
            {
                if (root != null && root.activeSelf) root.SetActive(false);
                return;
            }
            if (w <= 0.001f)
            {
                if (root == null || !root.activeSelf) return;
                SetRates(0f);
                if (LiveParticles == 0) root.SetActive(false);
                return;
            }
            Ensure();
            if (!root.activeSelf) root.SetActive(true);

            // Centre the storm on the patch of ground the camera is looking at, sized to the view.
            Vector3 camPos = cam.transform.position;
            Vector3 fwd = cam.transform.forward;
            float groundY = ColonyTileGrid.SampleGroundY(camPos);
            Vector3 focus;
            var plane = new Plane(Vector3.up, new Vector3(0f, groundY, 0f));
            var ray = new Ray(camPos, fwd);
            if (fwd.y < -0.05f && plane.Raycast(ray, out float hit) && hit < 900f)
                focus = ray.GetPoint(hit);
            else
                focus = camPos + new Vector3(fwd.x, 0f, fwd.z).normalized * 25f;
            float dist = Mathf.Clamp(Vector3.Distance(camPos, focus), 6f, 420f);
            focus.y = ColonyTileGrid.SampleGroundY(focus);
            root.transform.position = focus - Wind * dist * 0.45f;
            root.transform.rotation = Quaternion.LookRotation(Wind, Vector3.up);

            if (lastScale < 0f || Mathf.Abs(dist - lastScale) > lastScale * 0.08f)
            {
                lastScale = dist;
                Configure(dist);
            }
            SetRates(w);
        }

        static void SetRates(float w)
        {
            SetRate(streaks, MaxStreaks, w);
            SetRate(sheets, MaxSheets, w);
            SetRate(grit, MaxGrit, w);
        }

        static void SetRate(ParticleSystem ps, int max, float w)
        {
            if (ps == null) return;
            var e = ps.emission;
            e.rateOverTime = w * max / Mathf.Max(0.5f, ps.main.startLifetime.constantMax) * 0.9f;
        }

        /// <summary>Scale emitters to the camera distance: wide sweeping sheets in strategy view, crisp grit up close.</summary>
        static void Configure(float d)
        {
            float speed = 6f + d * 0.48f;
            float span = d * 1.9f;
            float life = Mathf.Clamp(span / speed, 1.3f, 5.2f);

            // 1. Fine streaking dust haze across mid-air.
            var m = streaks.main;
            m.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.85f, speed * 1.35f);
            m.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.65f, life);
            m.startSize = new ParticleSystem.MinMaxCurve(d * 0.0045f, d * 0.011f);
            var sh = streaks.shape;
            sh.scale = new Vector3(span, d * 0.24f, d * 0.65f);
            sh.position = new Vector3(0f, d * 0.10f, 0f);
            var r = streaks.GetComponent<ParticleSystemRenderer>();
            r.velocityScale = 0.06f;
            r.lengthScale = 8.5f;

            // 2. Wind-sheared horizontal dust sheets (stretched thin along the wind, never round cottonballs).
            var ms = sheets.main;
            ms.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.45f, speed * 0.72f);
            ms.startLifetime = new ParticleSystem.MinMaxCurve(life * 1.4f, life * 2.1f);
            ms.startSize = new ParticleSystem.MinMaxCurve(d * 0.032f, d * 0.068f);
            var ss = sheets.shape;
            ss.scale = new Vector3(span * 0.95f, d * 0.14f, d * 0.55f);
            ss.position = new Vector3(0f, d * 0.08f, 0.05f);
            var rs = sheets.GetComponent<ParticleSystemRenderer>();
            rs.velocityScale = 0.09f;
            rs.lengthScale = 12f;

            // 3. Grounded blowing grit skimming right along the regolith surface.
            var mg = grit.main;
            mg.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.95f, speed * 1.45f);
            mg.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.5f, life * 0.85f);
            mg.startSize = new ParticleSystem.MinMaxCurve(Mathf.Clamp(d * 0.0028f, 0.03f, 0.18f), Mathf.Clamp(d * 0.006f, 0.06f, 0.35f));
            var sg = grit.shape;
            sg.scale = new Vector3(span * 0.85f, Mathf.Clamp(d * 0.035f, 0.4f, 2.2f), d * 0.45f);
            sg.position = new Vector3(0f, Mathf.Clamp(d * 0.02f, 0.25f, 1.2f), 0f);
            var rg = grit.GetComponent<ParticleSystemRenderer>();
            rg.velocityScale = 0.045f;
            rg.lengthScale = 6.5f;
        }

        static void Ensure()
        {
            if (root != null) return;
            root = new GameObject("Dust Storm (visual)");
            Object.DontDestroyOnLoad(root);
            if (streakTex == null) streakTex = MakeWindStreak(64, 32);
            if (sheetTex == null) sheetTex = MakeWindSheet(128, 64);
            streakMat = MakeMat("DustStreak", streakTex);
            sheetMat = MakeMat("DustSheet", sheetTex);
            gritMat = MakeMat("DustGrit", streakTex);

            streaks = MakeSystem("Dust Streaks", MaxStreaks, streakMat, ParticleSystemRenderMode.Stretch,
                StreakColor, StreakColorPale, sortFudge: 0f);
            sheets = MakeSystem("Dust Sheets", MaxSheets, sheetMat, ParticleSystemRenderMode.Stretch,
                SheetColor, SheetColorPale, sortFudge: 8f);
            grit = MakeSystem("Ground Grit", MaxGrit, gritMat, ParticleSystemRenderMode.Stretch,
                GritColor, GritColorPale, sortFudge: -2f);
            lastScale = -1f;
        }

        static ParticleSystem MakeSystem(string name, int max, Material mat, ParticleSystemRenderMode mode, Color a, Color b, float sortFudge)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = ps.main;
            m.loop = true;
            m.playOnAwake = true;
            m.maxParticles = max;
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            m.useUnscaledTime = true; // wind keeps blowing while the colony clock is paused or sped up
            m.startColor = new ParticleSystem.MinMaxGradient(a, b);
            m.gravityModifier = 0f;
            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.rotation = Vector3.zero;
            sh.randomDirectionAmount = 0.03f;
            sh.alignToDirection = false;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.x = new ParticleSystem.MinMaxCurve(-0.45f, 0.45f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.12f, 0.18f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.45f;
            noise.frequency = 0.30f;
            noise.quality = ParticleSystemNoiseQuality.Low;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.18f), new GradientAlphaKey(1f, 0.78f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var em = ps.emission;
            em.enabled = true;
            em.rateOverTime = 0f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = mode;
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 1.4f;
            r.sortingFudge = sortFudge;
            ps.Play();
            return ps;
        }

        static Material MakeMat(string name, Texture2D tex)
        {
            Shader sh = Shader.Find("Hidden/TT/DustParticle") ?? Shader.Find("Sprites/Default");
            var m = new Material(sh) { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.mainTexture = tex;
            if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", Color.white);
            return m;
        }

        /// <summary>Anisotropic wind-streak texture: razor-soft longitudinal taper with thin vertical profile.</summary>
        static Texture2D MakeWindStreak(int width, int height)
        {
            var t = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "DustWindStreak",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            var px = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float ny = (y / (float)(height - 1)) * 2f - 1f;
                float vy = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(ny)), 2.4f);
                for (int x = 0; x < width; x++)
                {
                    float nx = (x / (float)(width - 1)) * 2f - 1f;
                    float vx = Mathf.Pow(Mathf.Clamp01(1f - nx * nx), 1.6f);
                    float a = vx * vy;
                    px[y * width + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                }
            }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        /// <summary>Wind-sheared wispy dust sheet texture: stratified horizontal noise bands, never a round puff.</summary>
        static Texture2D MakeWindSheet(int width, int height)
        {
            var t = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "DustWindSheet",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            var px = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float ny = (y / (float)(height - 1)) * 2f - 1f;
                float envY = Mathf.Pow(Mathf.Clamp01(1f - ny * ny), 2.2f);
                for (int x = 0; x < width; x++)
                {
                    float nx = (x / (float)(width - 1)) * 2f - 1f;
                    float envX = Mathf.Pow(Mathf.Clamp01(1f - nx * nx), 1.4f);
                    // Anisotropic noise: stretched 4.5x horizontally along the wind direction.
                    float n1 = Mathf.PerlinNoise(x * 0.035f + 2.3f, y * 0.16f + 5.1f);
                    float n2 = Mathf.PerlinNoise(x * 0.085f + 11.7f, y * 0.34f + 1.9f);
                    float wisp = Mathf.SmoothStep(0.24f, 0.86f, n1 * 0.68f + n2 * 0.32f);
                    float a = envX * envY * wisp;
                    px[y * width + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                }
            }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }
    }
}
