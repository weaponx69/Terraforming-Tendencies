using GameDevTV.RTS.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Next-sprint backlog (Brian t419u): the dust storm on screen. While <see cref="MainGameDayNight.StormBlend"/>
    /// is up, two light particle layers ride with the camera's view of the ground: fast wind-blown rust streaks
    /// and slow rolling dust banks. The amber fog, dimmer sun and ochre ambient live in MainGameDayNight.
    /// Cosmetic only: the storm rules (power, AIR, solar) stay in MainGameColony. Translucent on purpose, so the
    /// colony and the HUD stay readable and playable. WebGL budget: at most ~650 + 70 particles, one draw each.
    /// </summary>
    public static class MainGameDustStormVisuals
    {
        public const int MaxStreaks = 900;
        public const int MaxBanks = 70;
        static readonly Vector3 Wind = new Vector3(0.88f, 0f, 0.47f).normalized;
        static readonly Color StreakColor = new Color(0.80f, 0.48f, 0.26f, 0.60f);
        static readonly Color StreakColorPale = new Color(0.95f, 0.70f, 0.45f, 0.45f);
        static readonly Color BankColor = new Color(0.70f, 0.45f, 0.27f, 0.34f);
        static readonly Color BankColorPale = new Color(0.84f, 0.60f, 0.40f, 0.24f);

        static GameObject root;
        static ParticleSystem streaks, banks;
        static Material streakMat, bankMat;
        static Texture2D softTex, cloudTex;
        static float lastScale = -1f;

        /// <summary>True while any storm particle is on screen (for checks and screenshots).</summary>
        public static bool Visible => root != null && root.activeSelf;
        public static int LiveParticles =>
            (streaks != null ? streaks.particleCount : 0) + (banks != null ? banks.particleCount : 0);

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
            focus.y = groundY;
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
            if (streaks != null)
            {
                var e = streaks.emission;
                e.rateOverTime = w * MaxStreaks / Mathf.Max(0.5f, streaks.main.startLifetime.constantMax) * 0.9f;
            }
            if (banks != null)
            {
                var e = banks.emission;
                e.rateOverTime = w * MaxBanks / Mathf.Max(0.5f, banks.main.startLifetime.constantMax) * 0.9f;
            }
        }

        /// <summary>Scale the emitters to the view: a strategy view gets a wide storm, ride-along a close one.</summary>
        static void Configure(float d)
        {
            float speed = 4f + d * 0.42f;
            float span = d * 1.9f;
            float life = Mathf.Clamp(span / speed, 1.5f, 6f);

            var m = streaks.main;
            m.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.8f, speed * 1.25f);
            m.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.7f, life);
            m.startSize = new ParticleSystem.MinMaxCurve(d * 0.006f, d * 0.016f);
            var sh = streaks.shape;
            sh.scale = new Vector3(span, d * 0.30f, d * 0.6f);
            sh.position = new Vector3(0f, d * 0.12f, 0f);
            var r = streaks.GetComponent<ParticleSystemRenderer>();
            r.velocityScale = 0.05f;
            r.lengthScale = 6f;

            var mb = banks.main;
            mb.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.25f, speed * 0.45f);
            mb.startLifetime = new ParticleSystem.MinMaxCurve(life * 2.2f, life * 3.2f);
            mb.startSize = new ParticleSystem.MinMaxCurve(d * 0.22f, d * 0.48f);
            var sb = banks.shape;
            sb.scale = new Vector3(span * 0.9f, d * 0.2f, d * 0.4f);
            sb.position = new Vector3(0f, d * 0.16f, d * 0.05f);
        }

        static void Ensure()
        {
            if (root != null) return;
            root = new GameObject("Dust Storm (visual)");
            Object.DontDestroyOnLoad(root);
            if (softTex == null) softTex = MakeSoft(64, 2.2f, 0f);
            if (cloudTex == null) cloudTex = MakeSoft(128, 1.4f, 0.55f);
            streakMat = MakeMat("DustStreak", softTex);
            bankMat = MakeMat("DustBank", cloudTex);
            streaks = MakeSystem("Dust Streaks", MaxStreaks, streakMat, ParticleSystemRenderMode.Stretch,
                StreakColor, StreakColorPale);
            banks = MakeSystem("Dust Banks", MaxBanks, bankMat, ParticleSystemRenderMode.Billboard,
                BankColor, BankColorPale);
            var rot = banks.main;
            rot.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var rol = banks.rotationOverLifetime;
            rol.enabled = true;
            rol.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
            lastScale = -1f;
        }

        static ParticleSystem MakeSystem(string name, int max, Material mat, ParticleSystemRenderMode mode, Color a, Color b)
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
            m.useUnscaledTime = true; // the wind keeps blowing while the colony clock is paused or sped up
            m.startColor = new ParticleSystem.MinMaxGradient(a, b);
            m.gravityModifier = 0f;
            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.rotation = new Vector3(0f, 0f, 0f);
            // Emit along +Z of the root (the wind), with a little lift and gust.
            sh.randomDirectionAmount = 0.04f;
            sh.alignToDirection = false;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.x = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.15f, 0.35f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.6f;
            noise.frequency = 0.35f;
            noise.quality = ParticleSystemNoiseQuality.Low;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var em = ps.emission;
            em.enabled = true;
            em.rateOverTime = 0f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = mode;
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 2f;
            r.sortingFudge = mode == ParticleSystemRenderMode.Billboard ? 10f : 0f;
            ps.Play();
            return ps;
        }

        static Material MakeMat(string name, Texture2D tex)
        {
            Shader sh = Shader.Find("HDRP/Unlit");
            Material m;
            if (sh != null)
            {
                m = new Material(sh) { name = name, hideFlags = HideFlags.HideAndDontSave };
                if (m.HasProperty("_SurfaceType")) m.SetFloat("_SurfaceType", 1f);
                if (m.HasProperty("_BlendMode")) m.SetFloat("_BlendMode", 0f);
                if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = (int)RenderQueue.Transparent;
                if (m.HasProperty("_UnlitColorMap")) m.SetTexture("_UnlitColorMap", tex);
                else if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", tex);
                if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", Color.white);
                else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            }
            else
            {
                // Always-available fallback (alpha blended, vertex colour).
                m = new Material(Shader.Find("Sprites/Default")) { name = name, hideFlags = HideFlags.HideAndDontSave };
                m.mainTexture = tex;
            }
            m.mainTexture = tex;
            return m;
        }

        /// <summary>Soft round puff; <paramref name="cloud"/> adds a lumpy value-noise edge for the dust banks.</summary>
        static Texture2D MakeSoft(int size, float falloff, float cloud)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = cloud > 0f ? "DustCloud" : "DustSoft",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            var px = new Color32[size * size];
            float h = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - h) / h, dy = (y - h) / h;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - r), falloff);
                    if (cloud > 0f)
                    {
                        float n = Mathf.PerlinNoise(x * 0.07f + 3.1f, y * 0.07f + 7.7f) * 0.65f
                                  + Mathf.PerlinNoise(x * 0.19f + 11f, y * 0.19f + 5f) * 0.35f;
                        a *= Mathf.Lerp(1f, Mathf.SmoothStep(0.15f, 0.85f, n) * 1.4f, cloud);
                    }
                    px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }
    }
}
