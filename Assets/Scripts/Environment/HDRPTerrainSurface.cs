using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace GameDevTV.RTS.Environment
{
    /// <summary>
    /// HDRP multi-layer height-blended PBR surface for Mars and terraformed stages.
    /// Layer 0: Martian iron-oxide regolith &amp; pebbles (MarsDust)
    /// Layer 1: Stratified cliff bedrock (MarsCliff, exposed on steep slopes &amp; ridges)
    /// Layer 2: Damp thawed soil (DampSoil) transitioning to pioneer lichen/moss (LichenMoss)
    /// Layer 3: Lush terraformed meadow grass (LushGrass) in valleys &amp; flats as PlantCover grows.
    /// Also builds real 5-layer PBR TerrainLayers for PlanetTerrainBuilder.
    /// </summary>
    public static class HDRPTerrainSurface
    {
        const string ResRoot = "TT/HDRP_Terrain/";
        const int MaskResolution = 512;

        struct TexSet
        {
            public Texture2D Albedo;
            public Texture2D Normal;
            public Texture2D Mask;
            public Texture2D Height;
            public bool Valid => Albedo != null;
        }

        static TexSet dust, cliff, damp, lichen, grass;
        static bool loaded;

        // Cached terrain slope/height/noise field for fast zero-GC terraforming mask updates
        static int cachedPlanetId;
        static float[] cachedSlope01;
        static float[] cachedHeight01;
        static float[] cachedNoise01;
        static Texture2D liveMaskTex;
        static Color32[] maskPixels;
        static Material liveLayeredMat;
        static bool usingLichenInLayer2;
        static float lastDamp = -1f, lastMoss = -1f, lastGrass = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            cachedPlanetId = 0;
            cachedSlope01 = null;
            cachedHeight01 = null;
            cachedNoise01 = null;
            liveMaskTex = null;
            maskPixels = null;
            liveLayeredMat = null;
            usingLichenInLayer2 = false;
            lastDamp = lastMoss = lastGrass = -1f;
        }

        static void EnsureTexturesLoaded()
        {
            if (loaded && dust.Valid) return;
            loaded = true;
            dust = LoadSet("MarsDust");
            cliff = LoadSet("MarsCliff");
            damp = LoadSet("DampSoil");
            lichen = LoadSet("LichenMoss");
            grass = LoadSet("LushGrass");
        }

        static TexSet LoadSet(string prefix)
        {
            var s = new TexSet
            {
                Albedo = Resources.Load<Texture2D>(ResRoot + prefix + "_Albedo"),
                Normal = Resources.Load<Texture2D>(ResRoot + prefix + "_Normal"),
                Mask = Resources.Load<Texture2D>(ResRoot + prefix + "_MaskMap"),
                Height = Resources.Load<Texture2D>(ResRoot + prefix + "_Height")
            };
            ConfigureWrap(s.Albedo);
            ConfigureWrap(s.Normal);
            ConfigureWrap(s.Mask);
            ConfigureWrap(s.Height);
            return s;
        }

        static void ConfigureWrap(Texture2D tex)
        {
            if (tex == null) return;
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.anisoLevel = 8;
        }

        public static bool HasPbrAssets()
        {
            EnsureTexturesLoaded();
            return dust.Valid && cliff.Valid && damp.Valid && grass.Valid;
        }

        /// <summary>
        /// Builds an HDRP/LayeredLit 4-layer height-blended PBR material for the planet surface mesh.
        /// Returns null if the shader or PBR textures are unavailable (caller falls back to HDRP/Lit).
        /// </summary>
        public static Material TryBuildLayeredPlanetMaterial(PlanetGenerator planet, bool mainGameSurface)
        {
            EnsureTexturesLoaded();
            if (!dust.Valid || !cliff.Valid || !damp.Valid || !grass.Valid) return null;

            Shader shader = Shader.Find("HDRP/LayeredLit");
            if (shader == null) return null;

            EnsureTerrainCache(planet);
            EnsureMaskTexture();
            RebuildLayerMask(0f, 0f, 0f);

            var mat = new Material(shader)
            {
                name = "HDRP_MarsLayeredTerrain",
                hideFlags = HideFlags.HideAndDontSave
            };

            if (mat.HasProperty("_LayerCount")) mat.SetFloat("_LayerCount", 4f);
            if (mat.HasProperty("_SurfaceType")) mat.SetFloat("_SurfaceType", 0f);
            if (mat.HasProperty("_AlphaCutoffEnable")) mat.SetFloat("_AlphaCutoffEnable", 0f);
            if (mat.HasProperty("_DoubleSidedEnable")) mat.SetFloat("_DoubleSidedEnable", 0f);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 1f);
            if (mainGameSurface && mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);

            // Height-based blending so grass/moss/dust settle naturally into rock crevices instead of blurry linear fades
            if (mat.HasProperty("_UseHeightBasedBlend")) mat.SetFloat("_UseHeightBasedBlend", 1f);
            if (mat.HasProperty("_HeightTransition")) mat.SetFloat("_HeightTransition", 0.24f);
            if (mat.HasProperty("_LayerMaskMap"))
            {
                mat.SetTexture("_LayerMaskMap", liveMaskTex);
                mat.SetTextureScale("_LayerMaskMap", Vector2.one);
            }

            // World-scale crisp PBR tiling over the 2048m planet patch (~16m-22m per repeat)
            float patchScale = planet != null && planet.Config != null && planet.Config.PlanetPatchDiameter > 100f
                ? planet.Config.PlanetPatchDiameter / 18f
                : 96f;
            float tDust = Mathf.Clamp(patchScale, 48f, 140f);
            float tCliff = Mathf.Clamp(patchScale * 0.72f, 36f, 108f);
            float tSoil = Mathf.Clamp(patchScale * 0.85f, 42f, 120f);
            float tGrass = Mathf.Clamp(patchScale * 0.95f, 48f, 132f);

            bool polarIceCap = GameDevTV.RTS.MainGame.MainGameCampFlavor.Current == GameDevTV.RTS.MainGame.MainGameSectorSpecialty.PolarIce;
            if (polarIceCap)
            {
                // HGW-423: Scientifically realistic Martian polar ice sheet — bright white/cream water-ice surface with
                // CO2 frost sheen, faint reddish-tan layered dust banding on wind-carved scarps/troughs; pads stay crisp.
                ConfigureLayer(mat, 0, dust, new Color(0.95f, 0.96f, 0.98f, 1f), tDust, normalScale: 1.15f, smoothMax: 0.45f, aoMin: 0.30f);
                ConfigureLayer(mat, 1, cliff, new Color(0.76f, 0.63f, 0.54f, 1f), tCliff, normalScale: 1.85f, smoothMax: 0.24f, aoMin: 0.18f);
                ConfigureLayer(mat, 2, damp, new Color(0.86f, 0.93f, 0.98f, 1f), tSoil, normalScale: 1.10f, smoothMax: 0.58f, aoMin: 0.28f);
                ConfigureLayer(mat, 3, grass, new Color(0.88f, 0.95f, 0.93f, 1f), tGrass, normalScale: 1.05f, smoothMax: 0.35f, aoMin: 0.26f);
            }
            else
            {
                // HGW-366: High-contrast cutscene Mars palette — warm dusty terracotta regolith vs dark striated basalt cliffs
                ConfigureLayer(mat, 0, dust, new Color(0.92f, 0.72f, 0.58f, 1f), tDust, normalScale: 1.40f, smoothMax: 0.12f, aoMin: 0.20f);
                ConfigureLayer(mat, 1, cliff, new Color(0.48f, 0.37f, 0.32f, 1f), tCliff, normalScale: 1.90f, smoothMax: 0.20f, aoMin: 0.14f);
                ConfigureLayer(mat, 2, damp, new Color(0.88f, 0.84f, 0.80f, 1f), tSoil, normalScale: 1.20f, smoothMax: 0.30f, aoMin: 0.20f);
                ConfigureLayer(mat, 3, grass, new Color(0.86f, 0.94f, 0.80f, 1f), tGrass, normalScale: 1.10f, smoothMax: 0.14f, aoMin: 0.24f);
            }

            usingLichenInLayer2 = false;
            mat.EnableKeyword("_LAYEREDLIT_4_LAYERS");
            mat.EnableKeyword("_HEIGHT_BASED_BLEND");
            HDMaterial.ValidateMaterial(mat);

            liveLayeredMat = mat;
            lastDamp = 0f;
            lastMoss = 0f;
            lastGrass = 0f;
            return mat;
        }

        static void ConfigureLayer(
            Material mat, int idx, TexSet set, Color baseTint, float tile,
            float normalScale, float smoothMax, float aoMin)
        {
            var rep = new Vector2(tile, tile);
            string i = idx.ToString();

            if (mat.HasProperty("_BaseColor" + i)) mat.SetColor("_BaseColor" + i, baseTint);
            if (set.Albedo != null && mat.HasProperty("_BaseColorMap" + i))
            {
                mat.SetTexture("_BaseColorMap" + i, set.Albedo);
                mat.SetTextureScale("_BaseColorMap" + i, rep);
            }
            if (set.Normal != null && mat.HasProperty("_NormalMap" + i))
            {
                mat.SetTexture("_NormalMap" + i, set.Normal);
                mat.SetTextureScale("_NormalMap" + i, rep);
                if (mat.HasProperty("_NormalMapSpace" + i)) mat.SetFloat("_NormalMapSpace" + i, 0f);
                if (mat.HasProperty("_NormalScale" + i)) mat.SetFloat("_NormalScale" + i, normalScale);
                mat.EnableKeyword("_NORMALMAP" + i);
                mat.EnableKeyword("_NORMALMAP_TANGENT_SPACE" + i);
            }
            if (set.Mask != null && mat.HasProperty("_MaskMap" + i))
            {
                mat.SetTexture("_MaskMap" + i, set.Mask);
                mat.SetTextureScale("_MaskMap" + i, rep);
                if (mat.HasProperty("_AORemapMin" + i)) mat.SetFloat("_AORemapMin" + i, aoMin);
                if (mat.HasProperty("_AORemapMax" + i)) mat.SetFloat("_AORemapMax" + i, 1f);
                if (mat.HasProperty("_SmoothnessRemapMin" + i)) mat.SetFloat("_SmoothnessRemapMin" + i, 0.02f);
                if (mat.HasProperty("_SmoothnessRemapMax" + i)) mat.SetFloat("_SmoothnessRemapMax" + i, smoothMax);
                mat.EnableKeyword("_MASKMAP" + i);
            }
            if (set.Height != null && mat.HasProperty("_HeightMap" + i))
            {
                mat.SetTexture("_HeightMap" + i, set.Height);
                mat.SetTextureScale("_HeightMap" + i, rep);
                if (mat.HasProperty("_HeightAmplitude" + i)) mat.SetFloat("_HeightAmplitude" + i, 0.04f);
                mat.EnableKeyword("_HEIGHTMAP" + i);
            }
            if (mat.HasProperty("_Metallic" + i)) mat.SetFloat("_Metallic" + i, 0f);
            if (mat.HasProperty("_Smoothness" + i)) mat.SetFloat("_Smoothness" + i, smoothMax * 0.5f);
            if (mat.HasProperty("_InvTilingScale" + i)) mat.SetFloat("_InvTilingScale" + i, 1f / Mathf.Max(1f, tile));
        }

        /// <summary>
        /// Updates the live HDRP LayeredLit splat mask for current terraforming stages:
        /// damp01 (liquid water + soil treatment), moss01 (microbes/lichen), grass01 (outdoor plants &amp; meadow cover).
        /// </summary>
        public static void UpdateTerraformingBlend(float damp01, float moss01, float grass01)
        {
            if (liveLayeredMat == null || liveMaskTex == null || cachedSlope01 == null) return;
            damp01 = Mathf.Clamp01(damp01);
            moss01 = Mathf.Clamp01(moss01);
            grass01 = Mathf.Clamp01(grass01);

            if (Mathf.Abs(damp01 - lastDamp) < 0.015f
                && Mathf.Abs(moss01 - lastMoss) < 0.015f
                && Mathf.Abs(grass01 - lastGrass) < 0.015f)
                return;

            // Once pioneer lichen/moss establishes, swap Layer 2 from damp mud to LichenMoss PBR
            bool wantLichen = moss01 >= 0.25f && lichen.Valid;
            if (wantLichen != usingLichenInLayer2)
            {
                usingLichenInLayer2 = wantLichen;
                var set = wantLichen ? lichen : damp;
                var tint = wantLichen ? new Color(0.84f, 0.90f, 0.78f, 1f) : new Color(0.88f, 0.84f, 0.80f, 1f);
                Vector2 rep = liveLayeredMat.HasProperty("_BaseColorMap2")
                    ? liveLayeredMat.GetTextureScale("_BaseColorMap2")
                    : new Vector2(84f, 84f);
                ConfigureLayer(liveLayeredMat, 2, set, tint, rep.x, wantLichen ? 1.35f : 1.20f, wantLichen ? 0.16f : 0.28f, 0.20f);
                HDMaterial.ValidateMaterial(liveLayeredMat);
            }

            RebuildLayerMask(damp01, moss01, grass01);
            lastDamp = damp01;
            lastMoss = moss01;
            lastGrass = grass01;
        }

        static void EnsureTerrainCache(PlanetGenerator planet)
        {
            int id = planet != null ? planet.GetInstanceID() : -1;
            if (cachedPlanetId == id && cachedSlope01 != null && cachedSlope01.Length == MaskResolution * MaskResolution)
                return;

            cachedPlanetId = id;
            int total = MaskResolution * MaskResolution;
            cachedSlope01 = new float[total];
            cachedHeight01 = new float[total];
            cachedNoise01 = new float[total];

            float mapW = 2048f, mapH = 2048f;
            Vector3 origin = Vector3.zero;
            if (planet != null)
            {
                origin = planet.transform.position;
                if (planet.TryGetPatchWorldSize(out float pw, out float ph))
                {
                    mapW = Mathf.Max(16f, pw);
                    mapH = Mathf.Max(16f, ph);
                }
            }

            float minY = float.MaxValue, maxY = float.MinValue;
            var rawY = new float[total];
            float sampleStep = Mathf.Max(2f, mapW / MaskResolution);

            for (int z = 0; z < MaskResolution; z++)
            {
                float v = z / (float)(MaskResolution - 1);
                float wz = origin.z + v * mapH;
                for (int x = 0; x < MaskResolution; x++)
                {
                    float u = x / (float)(MaskResolution - 1);
                    float wx = origin.x + u * mapW;
                    int idx = z * MaskResolution + x;
                    float y = planet != null ? planet.SampleGroundY(new Vector3(wx, origin.y, wz)) : 0f;
                    rawY[idx] = y;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;

                    // Multi-octave organic breakup noise so biome transitions never look geometric
                    float n1 = Mathf.PerlinNoise(u * 11.3f + 3.1f, v * 11.3f + 7.7f);
                    float n2 = Mathf.PerlinNoise(u * 29.7f + 13.4f, v * 29.7f + 19.2f);
                    cachedNoise01[idx] = Mathf.Clamp01(n1 * 0.65f + n2 * 0.35f);
                }
            }

            float span = Mathf.Max(0.5f, maxY - minY);
            for (int z = 0; z < MaskResolution; z++)
            {
                int zm = Mathf.Max(0, z - 1);
                int zp = Mathf.Min(MaskResolution - 1, z + 1);
                for (int x = 0; x < MaskResolution; x++)
                {
                    int xm = Mathf.Max(0, x - 1);
                    int xp = Mathf.Min(MaskResolution - 1, x + 1);
                    int idx = z * MaskResolution + x;
                    cachedHeight01[idx] = Mathf.Clamp01((rawY[idx] - minY) / span);

                    float dx = (rawY[z * MaskResolution + xp] - rawY[z * MaskResolution + xm]) / (2f * sampleStep);
                    float dz = (rawY[zp * MaskResolution + x] - rawY[zm * MaskResolution + x]) / (2f * sampleStep);
                    float slope = Mathf.Sqrt(dx * dx + dz * dz);
                    // HGW-366: Normalize slope so Martian escarpments & crater rims (>= ~14.5 deg) expose dark basalt bedrock
                    cachedSlope01[idx] = Mathf.Clamp01(slope / 0.26f);
                }
            }
        }

        static void EnsureMaskTexture()
        {
            if (liveMaskTex != null) return;
            liveMaskTex = new Texture2D(MaskResolution, MaskResolution, TextureFormat.RGBA32, false, true)
            {
                name = "HDRP_MarsLayerMask",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            maskPixels = new Color32[MaskResolution * MaskResolution];
        }

        static void RebuildLayerMask(float damp01, float moss01, float grass01)
        {
            int total = MaskResolution * MaskResolution;
            float soilStage = Mathf.Clamp01(Mathf.Max(damp01 * 0.85f, moss01));

            for (int i = 0; i < total; i++)
            {
                float slope = cachedSlope01[i];
                float h = cachedHeight01[i];
                float n = cachedNoise01[i];

                // R = Layer 1 (Stratified Cliff Bedrock): strong dark basalt striations on mesa walls, crater rims, ridges & outcrops
                float strataBand = Mathf.Sin(h * 46f + n * 4.5f) * 0.10f;
                float cliffWeight = Mathf.SmoothStep(0.14f, 0.58f, slope * 1.12f + Mathf.Max(0f, h - 0.52f) * 0.38f + (n - 0.48f) * 0.28f + strataBand);

                // G = Layer 2 (Damp Soil -> Pioneer Lichen/Moss): grows in valleys, mid-slopes, and around rocky edges
                float dampMask = Mathf.SmoothStep(0.15f, 0.85f, (1f - h * 0.55f) + (n - 0.48f) * 0.55f);
                float soilWeight = soilStage * dampMask * (1f - cliffWeight * 0.65f);

                // B = Layer 3 (Lush Meadow Grass): carpets valleys & plains while keeping steep cliff faces rocky
                float grassNoise = Mathf.SmoothStep(0.08f, 0.82f, grass01 * 1.18f + (n - 0.5f) * 0.42f - h * 0.22f);
                float grassWeight = grass01 > 0.01f ? grassNoise * Mathf.Clamp01(1f - slope * 1.15f) : 0f;

                // Keep cliff rock prominent on steep faces even at full Living Planet
                if (cliffWeight > 0.65f)
                {
                    grassWeight *= Mathf.Clamp01((1f - cliffWeight) * 2.2f);
                }

                // HDRP LayeredLit interprets R=Layer1, G=Layer2, B=Layer3 (Layer 0 is base underneath)
                byte r = (byte)Mathf.Clamp(Mathf.RoundToInt(cliffWeight * 255f), 0, 255);
                byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(soilWeight * 255f), 0, 255);
                byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(grassWeight * 255f), 0, 255);
                maskPixels[i] = new Color32(r, g, b, 255);
            }

            liveMaskTex.SetPixels32(maskPixels);
            liveMaskTex.Apply(false, false);
        }

        /// <summary>
        /// Builds 5 crisp HDRP TerrainLayers (Dust, Cliff, DampSoil, LichenMoss, LushGrass) for Unity TerrainData.
        /// </summary>
        public static TerrainLayer[] BuildPbrTerrainLayers()
        {
            EnsureTexturesLoaded();
            if (!dust.Valid || !cliff.Valid) return null;

            return new[]
            {
                MakeTerrainLayer("MarsDustLayer", dust, new Vector2(18f, 18f), 1.15f, 0.14f),
                MakeTerrainLayer("MarsCliffLayer", cliff, new Vector2(24f, 24f), 1.45f, 0.18f),
                MakeTerrainLayer("DampSoilLayer", damp.Valid ? damp : dust, new Vector2(20f, 20f), 1.15f, 0.28f),
                MakeTerrainLayer("LichenMossLayer", lichen.Valid ? lichen : cliff, new Vector2(18f, 18f), 1.25f, 0.16f),
                MakeTerrainLayer("LushGrassLayer", grass.Valid ? grass : dust, new Vector2(16f, 16f), 1.05f, 0.14f),
            };
        }

        static TerrainLayer MakeTerrainLayer(string name, TexSet set, Vector2 tileSize, float normalScale, float smoothMax)
        {
            var layer = new TerrainLayer
            {
                name = name,
                diffuseTexture = set.Albedo,
                normalMapTexture = set.Normal,
                maskMapTexture = set.Mask,
                tileSize = tileSize,
                normalScale = normalScale,
                metallic = 0f,
                smoothness = smoothMax * 0.5f,
                diffuseRemapMin = Vector4.zero,
                diffuseRemapMax = Vector4.one,
                maskMapRemapMin = new Vector4(0f, 0.20f, 0f, 0.02f),
                maskMapRemapMax = new Vector4(0f, 1f, 1f, smoothMax),
                hideFlags = HideFlags.HideAndDontSave
            };
            return layer;
        }
    }
}
