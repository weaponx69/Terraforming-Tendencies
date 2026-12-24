using UnityEngine;

namespace GameDevTV.RTS.Units
{
    /// <summary>
    /// Attach to the Oxygen Processor prefab.
    /// Procedurally replaces its mesh with a tall metallic smokestack and adds
    /// a particle smoke effect that activates only when construction completes.
    /// </summary>
    [DefaultExecutionOrder(-100)] // Run Awake before BaseBuilding so MainRenderer is set correctly.
    [RequireComponent(typeof(BaseBuilding))]
    public class SmokestackVisuals : MonoBehaviour
    {
        [Header("Monolith Dimensions")]
        [SerializeField] private float width = 1.5f;
        [SerializeField] private float height = 6f;
        [SerializeField] private float depth = 1.5f;

        [Header("Custom Visuals")]
        [SerializeField] private GameObject visualPrefab;

        [Header("Appearance")]
        [SerializeField] private Color ghostColor = new Color(0.45f, 0.55f, 0.7f, 0.22f);  // translucent site/construction ghost
        [SerializeField] private Color finalColor = new Color(0.38f, 0.40f, 0.42f);           // dark industrial monolith

        [Header("Smoke")]
        [SerializeField] private float smokeEmissionRate = 6f;
        [SerializeField] private float smokeSpeed = 0.6f;

        // Exposed so BaseBuilding can query it during InitializeAsGhost and StartBuilding.
        public float Height => height;
        public Material GhostMaterial  { get; private set; }
        public Material FinalMaterial  { get; private set; }

        private BaseBuilding building;
        private ParticleSystem smokePS;
        private Transform visualRoot; // parent of all generated geometry

        private void Awake()
        {
            building = GetComponent<BaseBuilding>();

            // Create materials first — BaseBuilding.InitializeAsGhost may query GhostMaterial
            // immediately after Awake() via Worker.Build().
            GhostMaterial  = MakeMetal(ghostColor, metallic: 0.65f, smoothness: 0.15f, transparent: true);
            FinalMaterial  = MakeMetal(finalColor, metallic: 0.85f, smoothness: 0.20f, transparent: false);

            Transform baked = null;
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t != null && t.name == "Building Mesh")
                {
                    baked = t;
                    break;
                }
            }
            if (baked != null)
            {
                var bakedRenderer = baked.GetComponent<MeshRenderer>();
                if (bakedRenderer != null)
                {
                    building.SetMainRenderer(bakedRenderer);
                    // Keep the baked hull material for slot 0 on completion instead of the generic dark metal.
                    var baked0 = bakedRenderer.sharedMaterials.Length > 0 ? bakedRenderer.sharedMaterials[0] : null;
                    if (baked0 != null) FinalMaterial = baked0;
                }
                // Top of the mesh above the building origin (the footing extends below it).
                float top = bakedRenderer != null ? bakedRenderer.bounds.max.y - transform.position.y : height;
                BuildSmokeEffect(top);
                return;
            }

            // Destroy any existing renderer/filter that shipped with the prefab so it doesn't compete.
            foreach (var r in GetComponentsInChildren<MeshRenderer>())
            {
                if (r.gameObject != gameObject) DestroyImmediate(r.gameObject);
                else
                {
                    DestroyImmediate(r);
                    if (TryGetComponent<MeshFilter>(out var mf)) DestroyImmediate(mf);
                }
            }

            BuildGeometry();
            BuildSmokeEffect(height);

            // Tell BaseBuilding to treat the stack as the primary renderer
            // (used for ghost/placement material during construction).
            building.SetMainRenderer(visualRoot.GetComponentInChildren<MeshRenderer>());
        }

        // ── Geometry ─────────────────────────────────────────────────────────

        private void BuildGeometry()
        {
            visualRoot = new GameObject("SmokestackRoot").transform;
            visualRoot.SetParent(transform, false);
            visualRoot.localPosition = Vector3.zero;

            // Start opaque. Ghost/placement paths apply GhostMaterial explicitly
            // (InitializeAsGhost / StartBuilding / site-marker NeutralizeGhostSimulation).
            // Instant-complete reserved-site builds never go through those paths, so
            // seeding GhostMaterial here left OP stuck translucent after Start() restored
            // primaryMaterial captured from this Awake mesh.
            Material metalMat = FinalMaterial;

            GameObject go;
            if (visualPrefab != null)
            {
                go = Instantiate(visualPrefab, visualRoot);
                go.name = "CustomMonolith";
                // Scale the prefab to match dimensions, assuming it's a normalized 1x1x1 mesh.
                go.transform.localPosition = new Vector3(0, height * 0.5f, 0);
                go.transform.localScale = new Vector3(width, height, depth); 
            }
            else
            {
                // Single Monolith Cube
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Monolith";
                go.transform.SetParent(visualRoot, false);
                // Center of the cube needs to be half-height so it sits on the ground
                go.transform.localPosition = new Vector3(0, height * 0.5f, 0);
                go.transform.localScale = new Vector3(width, height, depth);
                Destroy(go.GetComponent<BoxCollider>()); // colliders handled by BaseBuilding
            }

            // Remove any colliders on the generated geometry
            foreach (var col in go.GetComponentsInChildren<Collider>())
            {
                Destroy(col);
            }

            // Assign materials
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                r.material = metalMat;
            }
        }

        private static Material MakeMetal(Color color, float metallic = 0.80f, float smoothness = 0.25f, bool transparent = false)
        {
            Shader shader = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            var mat = new Material(shader);
            if (transparent)
            {
                // URP Lit transparent surface (old Standard _Mode flags alone are ignored by URP).
                if (mat.HasProperty("_SurfaceType"))
                {
                    mat.SetFloat("_SurfaceType", 1f);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.DisableKeyword("_SURFACE_TYPE_OPAQUE");
                }

                mat.SetFloat("_Mode", 2); // Fade (Standard fallback)
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.EnableKeyword("_ALPHABLEND_ON");
                mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.renderQueue = 3000;
            }

            if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", color);
            else if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            mat.color = color;
            mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Glossiness", smoothness);
            return mat;
        }

        // ── Smoke ─────────────────────────────────────────────────────────────

        private void BuildSmokeEffect(float top)
        {
            GameObject smokeGO = new GameObject("SmokeEffect");
            smokeGO.transform.SetParent(transform, false);
            // Plume starts just above the vent stack's status lamp (mesh XZ from the building library).
            var vent = ColonyBuildingMeshLibrary.OxygenVentXZ;
            smokeGO.transform.localPosition = new Vector3(vent.x, top + 0.05f, vent.y);

            smokePS = smokeGO.AddComponent<ParticleSystem>();
            // Components start playing on add; keep it quiet until construction completes.
            smokePS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = smokePS.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime  = new ParticleSystem.MinMaxCurve(4f, 6f);
            main.startSpeed     = new ParticleSystem.MinMaxCurve(0.22f, 0.4f);
            main.startSize      = new ParticleSystem.MinMaxCurve(0.26f, 0.4f);
            main.startRotation  = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor     = new Color(0.9f, 0.91f, 0.93f, 1f);
            main.maxParticles   = 40;
            main.gravityModifier = 0f;

            var emission = smokePS.emission;
            emission.rateOverTime = 5f;

            // Thin upward cone from the stack mouth.
            var shape = smokePS.shape;
            shape.enabled   = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle     = 5f;
            shape.radius    = 0.04f;

            // Faint wisp that fades in, then thins out as it spreads.
            var col = smokePS.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[] { new(Color.white, 0f), new(Color.white, 1f) },
                new GradientAlphaKey[] { new(0f, 0f), new(0.4f, 0.15f), new(0.2f, 0.6f), new(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(grad);

            var size = smokePS.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 3f));

            var rot = smokePS.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);

            // Steady light breeze, plus a little turbulence so the plume curls instead of marching straight up.
            var vel = smokePS.velocityOverLifetime;
            vel.enabled = true;
            vel.space   = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.14f);
            vel.y = new ParticleSystem.MinMaxCurve(0f);
            vel.z = new ParticleSystem.MinMaxCurve(0.05f);
            var noise = smokePS.noise;
            noise.enabled   = true;
            noise.strength  = 0.12f;
            noise.frequency = 0.45f;

            var psr = smokeGO.GetComponent<ParticleSystemRenderer>();
            psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            psr.receiveShadows = false;
            var smokeMat = SoftSmokeMaterial();
            if (smokeMat != null) psr.sharedMaterial = smokeMat;
        }

        private static Material softSmokeMat;
        private static Texture2D softSmokeTex;

        /// <summary>Shared soft round puff material (URP particles, Sprites/Default fallback) so plumes are smooth, not square quads.</summary>
        private static Material SoftSmokeMaterial()
        {
            if (softSmokeMat != null) return softSmokeMat;
            if (softSmokeTex == null)
            {
                const int n = 64;
                softSmokeTex = new Texture2D(n, n, TextureFormat.RGBA32, false)
                {
                    name = "VentPuff", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave
                };
                var px = new Color32[n * n];
                float h = (n - 1) * 0.5f;
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = (x - h) / h, dy = (y - h) / h;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = Mathf.Pow(Mathf.Clamp01(1f - r), 1.6f);
                        float lump = Mathf.PerlinNoise(x * 0.12f + 2.3f, y * 0.12f + 9.1f);
                        a *= Mathf.Lerp(1f, Mathf.SmoothStep(0.2f, 0.8f, lump) * 1.3f, 0.45f);
                        px[y * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                    }
                softSmokeTex.SetPixels32(px);
                softSmokeTex.Apply(false, true);
            }

            Shader sh = Shader.Find("HDRP/Unlit");
            Material m;
            if (sh != null)
            {
                m = new Material(sh) { name = "VentPuffMat", hideFlags = HideFlags.HideAndDontSave };
                if (m.HasProperty("_SurfaceType")) m.SetFloat("_SurfaceType", 1f);
                if (m.HasProperty("_BlendMode")) m.SetFloat("_BlendMode", 0f);
                if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
                if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                if (m.HasProperty("_UnlitColorMap")) m.SetTexture("_UnlitColorMap", softSmokeTex);
                else if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", softSmokeTex);
                if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", Color.white);
                else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            }
            else
            {
                m = new Material(Shader.Find("Sprites/Default")) { name = "VentPuffMat", hideFlags = HideFlags.HideAndDontSave };
            }
            m.mainTexture = softSmokeTex;
            softSmokeMat = m;
            return m;
        }

        // Called by BaseBuilding.CompleteConstruction()
        public void ActivateSmoke()
        {
            // Swap every smokestack renderer to the final dark-metal material.
            if (visualRoot != null)
            {
                foreach (var r in visualRoot.GetComponentsInChildren<MeshRenderer>())
                    r.material = FinalMaterial;
            }

            // Keep BaseBuilding's restored material in sync so Start() cannot re-apply a
            // ghost primaryMaterial captured before construction completed.
            building?.SetPrimaryMaterial(FinalMaterial);

            if (smokePS != null && !smokePS.isPlaying)
                smokePS.Play();
        }
    }
}
