using System;
using System.Collections.Generic;
using GameDevTV.RTS.Utilities;
using UnityEngine;
using UnityEngine.Rendering;

namespace GameDevTV.RTS.Units
{
    /// <summary>
    /// HGW-370: Shared realistic hard-sci-fi Mars architecture mesh & HDRP/Lit PBR material kit
    /// across Ages I-V (Early Outpost -> Industrial Expansion -> Domed Settlements -> Martian Metropolis).
    /// Purely visual: zero gameplay, balance, collider, or save-schema changes.
    /// </summary>
    public static class MarsArchitectureMeshKit
    {
        // ── Shared HDRP/Lit PBR Materials ────────────────────────────────────────
        public static Material MatRibbedWhiteHull { get; private set; }
        public static Material MatPrintedRegolith { get; private set; }
        public static Material MatQuonsetSteel { get; private set; }
        public static Material MatDarkSteel { get; private set; }
        public static Material MatSilverTank { get; private set; }
        public static Material MatFoilInsulation { get; private set; }
        public static Material MatIceDome { get; private set; }
        public static Material MatWhiteDome { get; private set; }
        public static Material MatGeodesicGlass { get; private set; }
        public static Material MatBronzePod { get; private set; }
        public static Material MatSkyscraperDark { get; private set; }
        public static Material MatWarmWindow { get; private set; }
        public static Material MatCoolWindow { get; private set; }
        public static Material MatHydroponicGlow { get; private set; }
        public static Material MatKilopowerGlow { get; private set; }
        public static Material MatYellowAirlock { get; private set; }
        public static Material MatSolarPv { get; private set; }
        public static Material MatConcretePad { get; private set; }
        public static Material MatHescoGabion { get; private set; }
        public static Material MatParkGreen { get; private set; }
        public static Material MatTreeTrunk { get; private set; }
        public static Material MatWalkwayWhite { get; private set; }

        // ── Shared Procedural Meshes ─────────────────────────────────────────────
        public static Mesh UnitBox { get; private set; }
        public static Mesh UnitCyl { get; private set; }
        public static Mesh RibbedEggPod { get; private set; }
        public static Mesh QuonsetArch { get; private set; }
        public static Mesh PressurizedDome { get; private set; }
        public static Mesh IceHomeDome { get; private set; }
        public static Mesh GeodesicGlassDome { get; private set; }
        public static Mesh GeodesicStrutCage { get; private set; }
        public static Mesh ArchedGreenhouseBay { get; private set; }
        public static Mesh KilopowerCanopyTop { get; private set; }
        public static Mesh KilopowerCanopyUnder { get; private set; }
        public static Mesh DomedTank { get; private set; }
        public static Mesh BronzeSeedPod { get; private set; }
        public static Mesh SolarUmbrellaDisc { get; private set; }
        public static Mesh TreeCanopy { get; private set; }
        public static Mesh TurbineBlade { get; private set; }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int BaseColorMapId = Shader.PropertyToID("_BaseColorMap");
        static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        static readonly int NormalMapId = Shader.PropertyToID("_NormalMap");
        static readonly int BumpMapId = Shader.PropertyToID("_BumpMap");
        static readonly int NormalScaleId = Shader.PropertyToID("_NormalScale");
        static readonly int MaskMapId = Shader.PropertyToID("_MaskMap");
        static readonly int MetallicId = Shader.PropertyToID("_Metallic");
        static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        static readonly int EmissiveColorId = Shader.PropertyToID("_EmissiveColor");
        static readonly int EmissiveColorMapId = Shader.PropertyToID("_EmissiveColorMap");

        public static void EnsureReady()
        {
            EnsureMaterials();
            EnsureMeshes();
        }

        public static void SetNightEmissiveScale(float nightFactor01)
        {
            EnsureMaterials();
            float n = Mathf.Clamp01(nightFactor01);
            float w = Mathf.Lerp(0.85f, 3.2f, n);
            SetEmissive(MatWarmWindow, new Color(1.0f, 0.72f, 0.30f) * w);
            SetEmissive(MatCoolWindow, new Color(0.86f, 0.94f, 1.0f) * Mathf.Lerp(0.75f, 2.8f, n));
            SetEmissive(MatHydroponicGlow, new Color(0.45f, 0.95f, 0.42f) * Mathf.Lerp(0.9f, 2.6f, n));
            SetEmissive(MatKilopowerGlow, new Color(1.0f, 0.62f, 0.14f) * Mathf.Lerp(1.6f, 3.8f, n));
            SetEmissive(MatIceDome, new Color(0.96f, 0.84f, 0.62f) * Mathf.Lerp(0.24f, 0.95f, n));
            SetEmissive(MatSkyscraperDark, new Color(1.0f, 0.94f, 0.84f) * Mathf.Lerp(0.95f, 3.1f, n));
        }

        static void SetEmissive(Material m, Color hdr)
        {
            if (m != null && m.HasProperty(EmissiveColorId))
                m.SetColor(EmissiveColorId, hdr);
        }

        // ── Material Synthesis ───────────────────────────────────────────────────
        static void EnsureMaterials()
        {
            if (MatRibbedWhiteHull != null) return;

            Color marsDust = new Color(0.54f, 0.27f, 0.16f);

            MatRibbedWhiteHull = MakeTexturedMat("MarsArch_RibbedWhiteHull",
                new Color(0.84f, 0.83f, 0.80f), marsDust, 0.26f, 0.28f, 0.46f, 6, 4, false, 0.75f);

            MatPrintedRegolith = MakeRibbedRegolithMat("MarsArch_PrintedRegolith",
                new Color(0.74f, 0.57f, 0.42f), marsDust);

            MatQuonsetSteel = MakeCorrugatedMat("MarsArch_QuonsetSteel",
                new Color(0.32f, 0.35f, 0.33f), marsDust, 0.62f, 0.38f);

            MatDarkSteel = MakeTexturedMat("MarsArch_DarkSteel",
                new Color(0.20f, 0.22f, 0.26f), marsDust, 0.18f, 0.82f, 0.54f, 4, 4, false, 0.65f);

            MatSilverTank = MakeTexturedMat("MarsArch_SilverTank",
                new Color(0.76f, 0.78f, 0.81f), marsDust, 0.24f, 0.68f, 0.60f, 3, 8, false, 0.70f);

            MatFoilInsulation = MakeCorrugatedMat("MarsArch_FoilInsulation",
                new Color(0.82f, 0.74f, 0.52f), marsDust, 0.86f, 0.64f);

            MatIceDome = MakeLit("MarsArch_IceDome",
                new Color(0.88f, 0.92f, 0.96f), 0.74f, 0.04f, new Color(0.32f, 0.28f, 0.20f));

            MatWhiteDome = MakeTexturedMat("MarsArch_WhiteDome",
                new Color(0.91f, 0.92f, 0.93f), marsDust, 0.16f, 0.12f, 0.58f, 8, 6, false, 0.42f);

            MatGeodesicGlass = MakeLit("MarsArch_GeodesicGlass",
                new Color(0.34f, 0.56f, 0.66f), 0.92f, 0.18f, new Color(0.10f, 0.18f, 0.16f));

            MatBronzePod = MakeTexturedMat("MarsArch_BronzePod",
                new Color(0.72f, 0.52f, 0.28f), marsDust, 0.12f, 0.84f, 0.72f, 6, 8, false, 0.55f);

            MatSkyscraperDark = MakeSkyscraperMat("MarsArch_SkyscraperDark");

            MatWarmWindow = MakeLit("MarsArch_WarmWindow",
                new Color(1.0f, 0.82f, 0.46f), 0.50f, 0.05f, new Color(1.8f, 1.25f, 0.48f));

            MatCoolWindow = MakeLit("MarsArch_CoolWindow",
                new Color(0.86f, 0.95f, 1.0f), 0.55f, 0.05f, new Color(1.5f, 1.75f, 2.0f));

            MatHydroponicGlow = MakeLit("MarsArch_HydroponicGlow",
                new Color(0.50f, 0.92f, 0.46f), 0.45f, 0.04f, new Color(0.75f, 1.75f, 0.70f));

            MatKilopowerGlow = MakeLit("MarsArch_KilopowerGlow",
                new Color(1.0f, 0.74f, 0.24f), 0.35f, 0.05f, new Color(2.8f, 1.65f, 0.35f));

            MatYellowAirlock = MakeLit("MarsArch_YellowAirlock",
                new Color(0.90f, 0.68f, 0.14f), 0.40f, 0.25f);

            MatSolarPv = MakeSolarPvMat("MarsArch_SolarPv");

            MatConcretePad = MakeTexturedMat("MarsArch_ConcretePad",
                new Color(0.42f, 0.37f, 0.34f), marsDust, 0.35f, 0.04f, 0.20f, 4, 4, false, 0.50f);

            MatHescoGabion = MakeTexturedMat("MarsArch_HescoGabion",
                new Color(0.66f, 0.52f, 0.38f), marsDust, 0.42f, 0.05f, 0.16f, 8, 4, false, 0.85f);

            MatParkGreen = MakeLit("MarsArch_ParkGreen",
                new Color(0.20f, 0.48f, 0.22f), 0.16f, 0.0f);

            MatTreeTrunk = MakeLit("MarsArch_TreeTrunk",
                new Color(0.36f, 0.26f, 0.18f), 0.14f, 0.0f);

            MatWalkwayWhite = MakeTexturedMat("MarsArch_WalkwayWhite",
                new Color(0.86f, 0.88f, 0.90f), marsDust, 0.06f, 0.22f, 0.62f, 6, 3, false, 0.35f);
        }

        static Material MakeLit(string name, Color baseCol, float smoothness, float metallic, Color? emissive = null)
        {
            var m = TTShader.CreateLit(name) ?? new Material(TTShader.Lit());
            m.name = name;
            if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, baseCol);
            if (m.HasProperty(ColorId)) m.SetColor(ColorId, baseCol);
            if (m.HasProperty(SmoothnessId)) m.SetFloat(SmoothnessId, smoothness);
            if (m.HasProperty(MetallicId)) m.SetFloat(MetallicId, metallic);
            if (emissive.HasValue && m.HasProperty(EmissiveColorId))
            {
                m.SetColor(EmissiveColorId, emissive.Value);
                m.EnableKeyword("_EMISSIVE_COLOR_MAP");
            }
            return m;
        }

        static Material MakeTexturedMat(
            string name, Color baseCol, Color dustCol, float dustHeight,
            float metallic, float smoothness, int freqX, int freqY, bool horizontalRibs, float normalScale)
        {
            const int S = 128;
            var alb = new Texture2D(S, S, TextureFormat.RGBA32, true, false) { name = name + "_Alb", wrapMode = TextureWrapMode.Repeat };
            var nrm = new Texture2D(S, S, TextureFormat.RGBA32, true, true) { name = name + "_Nrm", wrapMode = TextureWrapMode.Repeat };
            var msk = new Texture2D(S, S, TextureFormat.RGBA32, true, true) { name = name + "_Msk", wrapMode = TextureWrapMode.Repeat };

            var hField = new float[S * S];
            var albPix = new Color32[S * S];
            var mskPix = new Color32[S * S];
            int cx = Mathf.Max(8, S / Mathf.Max(1, freqX));
            int cy = Mathf.Max(8, S / Mathf.Max(1, freqY));

            for (int y = 0; y < S; y++)
            {
                float v = y / (float)(S - 1);
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S;
                    float n1 = Mathf.PerlinNoise(u * 12f + 2.3f, v * 12f + 5.7f);
                    float n2 = Mathf.PerlinNoise(u * 32f + 9.1f, v * 32f + 1.4f);
                    int lx = x % cx;
                    int ly = y % cy;
                    bool seam = lx <= 1 || ly <= 1;
                    int px = x / cx;
                    int py = y / cy;
                    float tone = 0.94f + (((px * 29 + py * 13) & 7) / 7f) * 0.11f;
                    Color c = baseCol * tone;
                    float ao = 1f;
                    float h = 0.52f + (n2 - 0.5f) * 0.08f;

                    if (horizontalRibs)
                    {
                        float rib = Mathf.Sin(v * Mathf.PI * 2f * freqY);
                        h += rib * 0.22f;
                        c *= 0.93f + rib * 0.07f;
                    }
                    if (seam)
                    {
                        c *= 0.62f;
                        ao = 0.55f;
                        h = 0.18f;
                    }
                    float dust = dustHeight > 0.001f ? Mathf.Clamp01(1f - v / dustHeight) * (0.55f + n1 * 0.45f) : 0f;
                    c = Color.Lerp(c, dustCol, dust * 0.72f);
                    float met = Mathf.Lerp(metallic, 0.02f, dust);
                    float sm = Mathf.Lerp(smoothness, 0.12f, dust);

                    int idx = y * S + x;
                    hField[idx] = h;
                    albPix[idx] = c;
                    mskPix[idx] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(met * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(ao * 255f), 0, 255),
                        128,
                        (byte)Mathf.Clamp(Mathf.RoundToInt(sm * 255f), 0, 255));
                }
            }
            BakeNormals(hField, S, normalScale * 2.4f, nrm);
            alb.SetPixels32(albPix); alb.Apply(true, true);
            msk.SetPixels32(mskPix); msk.Apply(true, true);

            return BindPbr(name, alb, nrm, msk, metallic, smoothness, normalScale);
        }

        static Material MakeRibbedRegolithMat(string name, Color baseCol, Color dustCol)
        {
            // Horizontal 3D-printed sintered Martian regolith concrete layers
            return MakeTexturedMat(name, baseCol, dustCol, 0.28f, 0.04f, 0.24f, 2, 22, true, 0.95f);
        }

        static Material MakeCorrugatedMat(string name, Color baseCol, Color dustCol, float metallic, float smoothness)
        {
            return MakeTexturedMat(name, baseCol, dustCol, 0.24f, metallic, smoothness, 4, 24, true, 0.90f);
        }

        static Material MakeSolarPvMat(string name)
        {
            const int S = 128;
            var alb = new Texture2D(S, S, TextureFormat.RGBA32, true, false) { name = name + "_Alb", wrapMode = TextureWrapMode.Repeat };
            var nrm = new Texture2D(S, S, TextureFormat.RGBA32, true, true) { name = name + "_Nrm", wrapMode = TextureWrapMode.Repeat };
            var msk = new Texture2D(S, S, TextureFormat.RGBA32, true, true) { name = name + "_Msk", wrapMode = TextureWrapMode.Repeat };
            var hField = new float[S * S];
            var albPix = new Color32[S * S];
            var mskPix = new Color32[S * S];
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    bool grid = (x % 16 == 0) || (y % 16 == 0);
                    bool fine = (x % 4 == 0);
                    Color c = grid ? new Color(0.58f, 0.64f, 0.72f) : (fine ? new Color(0.08f, 0.16f, 0.34f) : new Color(0.05f, 0.11f, 0.26f));
                    int idx = y * S + x;
                    hField[idx] = grid ? 0.75f : 0.45f;
                    albPix[idx] = c;
                    mskPix[idx] = new Color32(120, 255, 128, (byte)(grid ? 140 : 215));
                }
            }
            BakeNormals(hField, S, 1.5f, nrm);
            alb.SetPixels32(albPix); alb.Apply(true, true);
            msk.SetPixels32(mskPix); msk.Apply(true, true);
            return BindPbr(name, alb, nrm, msk, 0.45f, 0.82f, 0.4f);
        }

        static Material MakeSkyscraperMat(string name)
        {
            // Dark charcoal/deep-navy glass curtain wall with crisp horizontal bands of warm-white and cool-white glowing windows
            const int S = 256;
            var alb = new Texture2D(S, S, TextureFormat.RGBA32, true, false) { name = name + "_Alb", wrapMode = TextureWrapMode.Repeat };
            var emi = new Texture2D(S, S, TextureFormat.RGBA32, true, false) { name = name + "_Emi", wrapMode = TextureWrapMode.Repeat };
            var nrm = new Texture2D(S, S, TextureFormat.RGBA32, true, true) { name = name + "_Nrm", wrapMode = TextureWrapMode.Repeat };
            var msk = new Texture2D(S, S, TextureFormat.RGBA32, true, true) { name = name + "_Msk", wrapMode = TextureWrapMode.Repeat };

            var hField = new float[S * S];
            var albPix = new Color32[S * S];
            var emiPix = new Color32[S * S];
            var mskPix = new Color32[S * S];

            Color darkFacade = new Color(0.09f, 0.11f, 0.16f);
            Color mullionCol = new Color(0.16f, 0.19f, 0.24f);
            Color warmWin = new Color(1.0f, 0.84f, 0.56f);
            Color coolWin = new Color(0.84f, 0.93f, 1.0f);

            for (int y = 0; y < S; y++)
            {
                int floorIdx = y / 16;
                int ly = y % 16;
                bool winBand = ly >= 4 && ly <= 10;
                for (int x = 0; x < S; x++)
                {
                    int colIdx = x / 16;
                    int lx = x % 16;
                    bool mullion = lx <= 1 || lx >= 15;
                    int hash = (floorIdx * 73 + colIdx * 37) & 31;
                    bool lit = winBand && !mullion && (hash < 21);
                    bool warm = (hash & 1) == 0;

                    Color c = darkFacade;
                    Color e = Color.black;
                    float h = 0.55f;
                    byte sm = 225;
                    byte met = 160;

                    if (mullion || !winBand)
                    {
                        c = mullion ? mullionCol : darkFacade;
                        h = 0.72f;
                        sm = 150;
                        met = 190;
                    }
                    else if (lit)
                    {
                        float dim = 0.72f + (hash % 5) * 0.07f;
                        Color wc = (warm ? warmWin : coolWin) * dim;
                        c = Color.Lerp(darkFacade, wc, 0.85f);
                        e = wc;
                        h = 0.35f;
                        sm = 235;
                        met = 40;
                    }

                    int idx = y * S + x;
                    hField[idx] = h;
                    albPix[idx] = c;
                    emiPix[idx] = e;
                    mskPix[idx] = new Color32(met, 255, 128, sm);
                }
            }
            BakeNormals(hField, S, 1.8f, nrm);
            alb.SetPixels32(albPix); alb.Apply(true, true);
            emi.SetPixels32(emiPix); emi.Apply(true, true);
            msk.SetPixels32(mskPix); msk.Apply(true, true);

            var m = BindPbr(name, alb, nrm, msk, 0.58f, 0.84f, 0.45f);
            if (m.HasProperty(EmissiveColorMapId))
            {
                m.SetTexture(EmissiveColorMapId, emi);
                m.EnableKeyword("_EMISSIVE_COLOR_MAP");
            }
            if (m.HasProperty(EmissiveColorId))
                m.SetColor(EmissiveColorId, new Color(1.45f, 1.38f, 1.25f));
            return m;
        }

        static Material BindPbr(string name, Texture2D alb, Texture2D nrm, Texture2D msk, float metallic, float smoothness, float normalScale)
        {
            var m = TTShader.CreateLit(name) ?? new Material(TTShader.Lit());
            m.name = name;
            if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, Color.white);
            if (m.HasProperty(ColorId)) m.SetColor(ColorId, Color.white);
            if (m.HasProperty(BaseColorMapId)) m.SetTexture(BaseColorMapId, alb);
            if (m.HasProperty(MainTexId)) m.SetTexture(MainTexId, alb);
            if (m.HasProperty(NormalMapId))
            {
                m.SetTexture(NormalMapId, nrm);
                m.EnableKeyword("_NORMALMAP");
                m.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
            }
            if (m.HasProperty(BumpMapId)) m.SetTexture(BumpMapId, nrm);
            if (m.HasProperty(NormalScaleId)) m.SetFloat(NormalScaleId, normalScale);
            if (m.HasProperty(MaskMapId))
            {
                m.SetTexture(MaskMapId, msk);
                m.EnableKeyword("_MASKMAP");
            }
            if (m.HasProperty(MetallicId)) m.SetFloat(MetallicId, metallic);
            if (m.HasProperty(SmoothnessId)) m.SetFloat(SmoothnessId, smoothness);
            return m;
        }

        static void BakeNormals(float[] hField, int S, float strength, Texture2D target)
        {
            var pix = new Color32[S * S];
            for (int y = 0; y < S; y++)
            {
                int ym = (y - 1 + S) % S;
                int yp = (y + 1) % S;
                for (int x = 0; x < S; x++)
                {
                    int xm = (x - 1 + S) % S;
                    int xp = (x + 1) % S;
                    float dx = (hField[y * S + xp] - hField[y * S + xm]) * strength;
                    float dy = (hField[yp * S + x] - hField[ym * S + x]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    pix[y * S + x] = new Color32(
                        (byte)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f),
                        255);
                }
            }
            target.SetPixels32(pix);
            target.Apply(true, true);
        }

        // ── Procedural Meshes ────────────────────────────────────────────────────
        static void EnsureMeshes()
        {
            if (UnitBox != null) return;
            UnitBox = BuildUnitBox();
            UnitCyl = BuildUnitCylinder(16);
            RibbedEggPod = BuildRibbedEggPodMesh();
            QuonsetArch = BuildQuonsetArchMesh();
            PressurizedDome = BuildLatheDome(24, 12, 1.0f, 0.92f, false);
            IceHomeDome = BuildLatheDome(24, 14, 1.0f, 0.86f, true);
            GeodesicGlassDome = BuildLatheDome(14, 6, 1.0f, 0.92f, false);
            GeodesicStrutCage = BuildGeodesicStrutCageMesh(14, 6, 1.015f, 0.935f, 0.028f);
            ArchedGreenhouseBay = BuildQuonsetArchMesh();
            KilopowerCanopyTop = BuildKilopowerCanopyMesh(true);
            KilopowerCanopyUnder = BuildKilopowerCanopyMesh(false);
            DomedTank = BuildDomedTankMesh();
            BronzeSeedPod = BuildBronzeSeedPodMesh();
            SolarUmbrellaDisc = BuildSolarUmbrellaMesh();
            TreeCanopy = BuildTreeCanopyMesh();
            TurbineBlade = BuildTurbineBladeMesh();
        }

        static Mesh BuildUnitBox()
        {
            var m = new Mesh { name = "MarsArch_UnitBox" };
            Vector3[] c =
            {
                new(-0.5f, 0f, -0.5f), new(0.5f, 0f, -0.5f), new(0.5f, 1f, -0.5f), new(-0.5f, 1f, -0.5f),
                new(-0.5f, 0f,  0.5f), new(0.5f, 0f,  0.5f), new(0.5f, 1f,  0.5f), new(-0.5f, 1f,  0.5f)
            };
            int[][] f =
            {
                new[]{0,3,2,1}, new[]{5,6,7,4}, new[]{4,7,3,0},
                new[]{1,2,6,5}, new[]{3,7,6,2}, new[]{4,0,1,5}
            };
            var v = new List<Vector3>(24);
            var uv = new List<Vector2>(24);
            var t = new List<int>(36);
            for (int i = 0; i < 6; i++)
            {
                int b = v.Count;
                v.Add(c[f[i][0]]); v.Add(c[f[i][1]]); v.Add(c[f[i][2]]); v.Add(c[f[i][3]]);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(0, 1)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(1, 0));
                t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3);
            }
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static Mesh BuildUnitCylinder(int segs)
        {
            var m = new Mesh { name = "MarsArch_UnitCyl" };
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            for (int i = 0; i <= segs; i++)
            {
                float u = i / (float)segs;
                float a = u * Mathf.PI * 2f;
                float cx = Mathf.Cos(a) * 0.5f;
                float cz = Mathf.Sin(a) * 0.5f;
                v.Add(new Vector3(cx, 0f, cz)); uv.Add(new Vector2(u * 2f, 0f));
                v.Add(new Vector3(cx, 1f, cz)); uv.Add(new Vector2(u * 2f, 1f));
            }
            for (int i = 0; i < segs; i++)
            {
                int b = i * 2;
                t.Add(b); t.Add(b + 1); t.Add(b + 3);
                t.Add(b); t.Add(b + 3); t.Add(b + 2);
            }
            int topC = v.Count;
            v.Add(new Vector3(0f, 1f, 0f)); uv.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                v.Add(new Vector3(Mathf.Cos(a) * 0.5f, 1f, Mathf.Sin(a) * 0.5f));
                uv.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
            }
            for (int i = 0; i < segs; i++)
            {
                t.Add(topC); t.Add(topC + 1 + ((i + 1) % segs)); t.Add(topC + 1 + i);
            }
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static Mesh BuildLatheProfile(string name, int segs, Vector2[] profile)
        {
            var m = new Mesh { name = name };
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            int rings = profile.Length;
            for (int r = 0; r < rings; r++)
            {
                float vv = r / (float)(rings - 1);
                float rad = profile[r].x;
                float y = profile[r].y;
                for (int s = 0; s <= segs; s++)
                {
                    float uu = s / (float)segs;
                    float a = uu * Mathf.PI * 2f;
                    v.Add(new Vector3(Mathf.Cos(a) * rad, y, Mathf.Sin(a) * rad));
                    uv.Add(new Vector2(uu * 2f, vv));
                }
            }
            int stride = segs + 1;
            for (int r = 0; r < rings - 1; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int a = r * stride + s;
                    int b = (r + 1) * stride + s;
                    t.Add(a); t.Add(b); t.Add(b + 1);
                    t.Add(a); t.Add(b + 1); t.Add(a + 1);
                }
            }
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static Mesh BuildRibbedEggPodMesh()
        {
            // 3D-printed tapered tan egg/bullet habitat pod (radius 1.0 at base -> rounded dome apex at y=2.5)
            const int rings = 20;
            var profile = new Vector2[rings];
            for (int i = 0; i < rings; i++)
            {
                float t = i / (float)(rings - 1);
                float y = t * 2.5f;
                float baseR;
                if (t < 0.72f)
                {
                    // Gentle bullet taper from 1.0 -> 0.78
                    float u = t / 0.72f;
                    baseR = Mathf.Lerp(1.0f, 0.78f, u * u * 0.75f + u * 0.25f);
                }
                else
                {
                    // Smooth egg dome cap
                    float u = (t - 0.72f) / 0.28f;
                    baseR = 0.78f * Mathf.Cos(u * Mathf.PI * 0.5f);
                }
                // Subtle 3D-printed horizontal rib bulge
                float rib = (i > 0 && i < rings - 2) ? Mathf.Sin(t * Mathf.PI * 16f) * 0.025f : 0f;
                profile[i] = new Vector2(Mathf.Max(0f, baseR + rib), y);
            }
            return BuildLatheProfile("MarsArch_RibbedEggPod", 20, profile);
        }

        static Mesh BuildBronzeSeedPodMesh()
        {
            // Metallic bronze/gold pointed seed/teardrop civic pod (y=0..1, max radius 0.55 around y=0.32, pointed apex at y=1.0)
            const int rings = 18;
            var profile = new Vector2[rings];
            for (int i = 0; i < rings; i++)
            {
                float t = i / (float)(rings - 1);
                float r;
                if (t < 0.06f) r = Mathf.Lerp(0.36f, 0.44f, t / 0.06f);
                else if (t < 0.35f) r = 0.44f + 0.14f * Mathf.Sin(((t - 0.06f) / 0.29f) * Mathf.PI * 0.5f);
                else
                {
                    float u = (t - 0.35f) / 0.65f;
                    r = 0.58f * Mathf.Pow(1f - u, 1.25f);
                }
                profile[i] = new Vector2(Mathf.Max(0f, r), t);
            }
            return BuildLatheProfile("MarsArch_BronzeSeedPod", 20, profile);
        }

        static Mesh BuildDomedTankMesh()
        {
            const int rings = 12;
            var profile = new Vector2[rings];
            profile[0] = new Vector2(0.50f, 0f);
            profile[1] = new Vector2(0.50f, 0.25f);
            profile[2] = new Vector2(0.50f, 0.50f);
            profile[3] = new Vector2(0.50f, 0.75f);
            for (int i = 4; i < rings; i++)
            {
                float u = (i - 4) / (float)(rings - 5);
                float a = u * Mathf.PI * 0.5f;
                profile[i] = new Vector2(0.50f * Mathf.Cos(a), 0.75f + 0.25f * Mathf.Sin(a));
            }
            return BuildLatheProfile("MarsArch_DomedTank", 16, profile);
        }

        static Mesh BuildLatheDome(int segs, int rings, float radius, float height, bool puffyIceLobes)
        {
            var profile = new Vector2[rings + 1];
            for (int r = 0; r <= rings; r++)
            {
                float t = r / (float)rings;
                float a = t * Mathf.PI * 0.5f;
                float rad = Mathf.Cos(a) * radius;
                float y = Mathf.Sin(a) * height;
                if (puffyIceLobes && r > 0 && r < rings)
                    rad += Mathf.Abs(Mathf.Sin(t * Mathf.PI * 4f)) * 0.055f;
                profile[r] = new Vector2(Mathf.Max(0f, rad), y);
            }
            return BuildLatheProfile(puffyIceLobes ? "MarsArch_IceHomeDome" : "MarsArch_Dome", segs, profile);
        }

        static Mesh BuildQuonsetArchMesh()
        {
            // Half-pipe arched shell along Z (-0.5..+0.5), width X (-0.5..+0.5), height Y (0..0.5)
            const int arcSegs = 14;
            const int lenSegs = 6;
            var m = new Mesh { name = "MarsArch_QuonsetArch" };
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            for (int z = 0; z <= lenSegs; z++)
            {
                float uz = z / (float)lenSegs;
                float pz = uz - 0.5f;
                for (int i = 0; i <= arcSegs; i++)
                {
                    float ua = i / (float)arcSegs;
                    float a = ua * Mathf.PI;
                    float px = Mathf.Cos(a) * 0.5f;
                    float py = Mathf.Sin(a) * 0.5f;
                    v.Add(new Vector3(px, py, pz));
                    uv.Add(new Vector2(ua * 2f, uz * 2f));
                }
            }
            int stride = arcSegs + 1;
            for (int z = 0; z < lenSegs; z++)
            {
                for (int i = 0; i < arcSegs; i++)
                {
                    int a = z * stride + i;
                    int b = (z + 1) * stride + i;
                    t.Add(a); t.Add(a + 1); t.Add(b + 1);
                    t.Add(a); t.Add(b + 1); t.Add(b);
                }
            }
            // Front and back arched endcaps
            for (int end = 0; end < 2; end++)
            {
                float pz = end == 0 ? -0.5f : 0.5f;
                int centerIdx = v.Count;
                v.Add(new Vector3(0f, 0f, pz));
                uv.Add(new Vector2(0.5f, 0f));
                for (int i = 0; i <= arcSegs; i++)
                {
                    float a = (i / (float)arcSegs) * Mathf.PI;
                    v.Add(new Vector3(Mathf.Cos(a) * 0.5f, Mathf.Sin(a) * 0.5f, pz));
                    uv.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, Mathf.Sin(a)));
                }
                for (int i = 0; i < arcSegs; i++)
                {
                    if (end == 0) { t.Add(centerIdx); t.Add(centerIdx + 1 + i); t.Add(centerIdx + 2 + i); }
                    else { t.Add(centerIdx); t.Add(centerIdx + 2 + i); t.Add(centerIdx + 1 + i); }
                }
            }
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static Mesh BuildGeodesicStrutCageMesh(int segs, int rings, float radius, float height, float thick)
        {
            var m = new Mesh { name = "MarsArch_GeodesicStruts" };
            var v = new List<Vector3>();
            var t = new List<int>();

            Vector3 Pt(int r, int s)
            {
                float a = (r / (float)rings) * Mathf.PI * 0.5f;
                float th = ((s % segs) + (r % 2) * 0.5f) * (Mathf.PI * 2f / segs);
                float rad = Mathf.Cos(a) * radius;
                return new Vector3(Mathf.Cos(th) * rad, Mathf.Sin(a) * height, Mathf.Sin(th) * rad);
            }

            void AddStrut(Vector3 p0, Vector3 p1)
            {
                Vector3 dir = p1 - p0;
                float len = dir.magnitude;
                if (len < 0.001f) return;
                Vector3 fwd = dir / len;
                Vector3 up = Mathf.Abs(Vector3.Dot(fwd, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up;
                Vector3 right = Vector3.Cross(fwd, up).normalized * thick;
                up = Vector3.Cross(right, fwd).normalized * thick;
                int b = v.Count;
                v.Add(p0 - right - up); v.Add(p0 + right - up); v.Add(p0 + right + up); v.Add(p0 - right + up);
                v.Add(p1 - right - up); v.Add(p1 + right - up); v.Add(p1 + right + up); v.Add(p1 - right + up);
                int[] quads = { 0,1,5,4, 1,2,6,5, 2,3,7,6, 3,0,4,7 };
                for (int q = 0; q < quads.Length; q += 4)
                {
                    t.Add(b + quads[q]); t.Add(b + quads[q + 1]); t.Add(b + quads[q + 2]);
                    t.Add(b + quads[q]); t.Add(b + quads[q + 2]); t.Add(b + quads[q + 3]);
                }
            }

            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    Vector3 p0 = Pt(r, s);
                    Vector3 pNext = Pt(r, s + 1);
                    Vector3 pUp0 = Pt(r + 1, s);
                    Vector3 pUp1 = Pt(r + 1, (r % 2 == 0) ? (s + segs - 1) : (s + 1));
                    AddStrut(p0, pNext);
                    AddStrut(p0, pUp0);
                    if (r < rings - 1) AddStrut(p0, pUp1);
                }
            }

            m.SetVertices(v); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static Mesh BuildKilopowerCanopyMesh(bool top)
        {
            // Wide flat circular mushroom radiator canopy (radius 1.0, slight dome top, flat glowing underside)
            const int segs = 20;
            var m = new Mesh { name = top ? "MarsArch_KilopowerTop" : "MarsArch_KilopowerUnder" };
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            float centerY = top ? 0.14f : 0.0f;
            float rimY = top ? 0.04f : 0.01f;
            v.Add(new Vector3(0f, centerY, 0f)); uv.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                v.Add(new Vector3(Mathf.Cos(a), rimY, Mathf.Sin(a)));
                uv.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
            }
            for (int i = 0; i < segs; i++)
            {
                int n = 1 + ((i + 1) % segs);
                int c = 1 + i;
                if (top) { t.Add(0); t.Add(n); t.Add(c); }
                else { t.Add(0); t.Add(c); t.Add(n); }
            }
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static Mesh BuildSolarUmbrellaMesh()
        {
            // 12-petal circular flower/umbrella solar collector disc
            const int petals = 12;
            var m = new Mesh { name = "MarsArch_SolarUmbrella" };
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            v.Add(new Vector3(0f, 0.08f, 0f)); uv.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < petals * 2; i++)
            {
                float a = (i / (float)(petals * 2)) * Mathf.PI * 2f;
                float r = (i % 2 == 0) ? 1.0f : 0.88f;
                float y = (i % 2 == 0) ? 0.0f : 0.03f;
                v.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
                uv.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
            }
            int ringCount = petals * 2;
            for (int i = 0; i < ringCount; i++)
            {
                int c = 1 + i;
                int n = 1 + ((i + 1) % ringCount);
                t.Add(0); t.Add(n); t.Add(c);
                t.Add(0); t.Add(c); t.Add(n); // double-sided for underside visibility
            }
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static Mesh BuildTreeCanopyMesh()
        {
            var m = new Mesh { name = "MarsArch_TreeCanopy" };
            var v = new List<Vector3>();
            var t = new List<int>();
            void AddPuff(Vector3 off, float rad)
            {
                int b = v.Count;
                const int segs = 8;
                const int rings = 5;
                for (int r = 0; r <= rings; r++)
                {
                    float phi = (r / (float)rings) * Mathf.PI;
                    float y = -Mathf.Cos(phi) * rad;
                    float rr = Mathf.Sin(phi) * rad;
                    for (int s = 0; s < segs; s++)
                    {
                        float th = (s / (float)segs) * Mathf.PI * 2f;
                        v.Add(off + new Vector3(Mathf.Cos(th) * rr, y, Mathf.Sin(th) * rr));
                    }
                }
                for (int r = 0; r < rings; r++)
                    for (int s = 0; s < segs; s++)
                    {
                        int a = b + r * segs + s;
                        int a2 = b + r * segs + ((s + 1) % segs);
                        int c = b + (r + 1) * segs + s;
                        int c2 = b + (r + 1) * segs + ((s + 1) % segs);
                        t.Add(a); t.Add(c); t.Add(c2);
                        t.Add(a); t.Add(c2); t.Add(a2);
                    }
            }
            AddPuff(new Vector3(0f, 0.55f, 0f), 0.52f);
            AddPuff(new Vector3(0.32f, 0.42f, 0.18f), 0.36f);
            AddPuff(new Vector3(-0.30f, 0.44f, -0.15f), 0.38f);
            AddPuff(new Vector3(0.05f, 0.85f, -0.10f), 0.32f);
            m.SetVertices(v); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static Mesh BuildTurbineBladeMesh()
        {
            // Aerodynamic tapered blade extending from y=0 to y=1
            var m = new Mesh { name = "MarsArch_TurbineBlade" };
            Vector3[] verts =
            {
                new(-0.045f, 0.0f, -0.025f), new(0.045f, 0.0f, -0.025f), new(0.045f, 0.0f, 0.025f), new(-0.045f, 0.0f, 0.025f),
                new(-0.075f, 0.22f, -0.022f), new(0.075f, 0.22f, -0.022f), new(0.065f, 0.22f, 0.022f), new(-0.065f, 0.22f, 0.022f),
                new(-0.018f, 1.0f, -0.008f), new(0.018f, 1.0f, -0.008f), new(0.015f, 1.0f, 0.008f), new(-0.015f, 1.0f, 0.008f)
            };
            int[] tris =
            {
                0,4,5, 0,5,1, 1,5,6, 1,6,2, 2,6,7, 2,7,3, 3,7,4, 3,4,0,
                4,8,9, 4,9,5, 5,9,10, 5,10,6, 6,10,11, 6,11,7, 7,11,8, 7,8,4,
                8,11,10, 8,10,9
            };
            m.SetVertices(verts); m.SetTriangles(tris, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        // ── Part Helper ──────────────────────────────────────────────────────────
        public static GameObject Part(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            return go;
        }

        public static void AddTree(Transform parent, Vector3 localPos, float scale)
        {
            EnsureReady();
            Part(parent, "TreeTrunk", UnitCyl, MatTreeTrunk, localPos, Quaternion.identity, new Vector3(0.18f * scale, 0.90f * scale, 0.18f * scale));
            Part(parent, "TreeCrown", TreeCanopy, MatParkGreen, localPos + new Vector3(0f, 0.62f * scale, 0f), Quaternion.identity, Vector3.one * (0.85f * scale));
        }

        // ══════════════════════════════════════════════════════════════════════════
        // STAGE 1: AGE I — EARLY OUTPOST COMPOSITES
        // ══════════════════════════════════════════════════════════════════════════

        public static void AddEarlyOutpostHab(Transform parent, Vector3 pos, float yawDeg, bool includeIceHome, float scale = 1f)
        {
            EnsureReady();
            var g = new GameObject("EarlyOutpostHab");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            g.transform.localScale = Vector3.one * scale;
            var t = g.transform;

            // Regolith burial berm cushion beneath cylindrical hab
            Part(t, "RegolithMound", PressurizedDome, MatHescoGabion, new Vector3(-0.2f, 0f, 0f), Quaternion.identity, new Vector3(2.3f, 0.55f, 1.55f));
            // Ribbed white horizontal cylindrical habitat shell
            Part(t, "HabCylinder", UnitCyl, MatRibbedWhiteHull, new Vector3(-1.45f, 0.78f, 0f), Quaternion.Euler(0f, 0f, -90f), new Vector3(1.42f, 2.6f, 1.42f));
            // Structural steel rib rings
            for (int i = 0; i < 4; i++)
                Part(t, "Rib_" + i, UnitCyl, MatDarkSteel, new Vector3(-1.25f + i * 0.74f, 0.78f, 0f), Quaternion.Euler(0f, 0f, -90f), new Vector3(1.50f, 0.10f, 1.50f));
            // Yellow-trimmed arched airlock door on +X end
            Part(t, "AirlockVestibule", UnitBox, MatRibbedWhiteHull, new Vector3(1.22f, 0.08f, 0f), Quaternion.identity, new Vector3(0.55f, 1.15f, 0.92f));
            Part(t, "AirlockYellowTrim", QuonsetArch, MatYellowAirlock, new Vector3(1.46f, 0.10f, 0f), Quaternion.Euler(0f, 90f, 0f), new Vector3(0.76f, 1.45f, 0.14f));
            Part(t, "AirlockDoor", UnitBox, MatDarkSteel, new Vector3(1.50f, 0.14f, 0f), Quaternion.identity, new Vector3(0.08f, 0.85f, 0.52f));
            // Warm glowing side viewport
            Part(t, "HabViewport", UnitBox, MatWarmWindow, new Vector3(-0.2f, 0.78f, 0.71f), Quaternion.identity, new Vector3(0.72f, 0.30f, 0.06f));
            // Side propellant/water tanks
            Part(t, "SideTankA", DomedTank, MatSilverTank, new Vector3(-0.85f, 0.06f, -1.05f), Quaternion.identity, new Vector3(0.52f, 1.25f, 0.52f));
            Part(t, "SideTankB", DomedTank, MatSilverTank, new Vector3(-0.22f, 0.06f, -1.05f), Quaternion.identity, new Vector3(0.52f, 1.25f, 0.52f));

            if (includeIceHome)
            {
                // NASA Langley Mars Ice Home: puffy white translucent-ice dome with warm interior glow
                Part(t, "IceTunnel", UnitCyl, MatWalkwayWhite, new Vector3(-0.2f, 0.45f, 0.75f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.62f, 0.85f, 0.62f));
                Part(t, "IceHomeBase", UnitCyl, MatConcretePad, new Vector3(-0.2f, 0f, 2.05f), Quaternion.identity, new Vector3(2.35f, 0.16f, 2.35f));
                Part(t, "IceHomeDome", IceHomeDome, MatIceDome, new Vector3(-0.2f, 0.14f, 2.05f), Quaternion.identity, new Vector3(1.12f, 1.28f, 1.12f));
                Part(t, "IceHomeGlowRing", UnitCyl, MatWarmWindow, new Vector3(-0.2f, 0.22f, 2.05f), Quaternion.identity, new Vector3(1.90f, 0.26f, 1.90f));
            }
        }

        public static void AddQuonsetHut(Transform parent, Vector3 pos, float yawDeg, float scale = 1f)
        {
            EnsureReady();
            var g = new GameObject("QuonsetHut");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            g.transform.localScale = Vector3.one * scale;
            var t = g.transform;

            Part(t, "Pad", UnitBox, MatConcretePad, Vector3.zero, Quaternion.identity, new Vector3(3.4f, 0.10f, 2.8f));
            // Dark-grey/muted-green corrugated Quonset half-pipe shell
            Part(t, "QuonsetShell", QuonsetArch, MatQuonsetSteel, new Vector3(-0.25f, 0.10f, 0f), Quaternion.Euler(0f, 90f, 0f), new Vector3(2.15f, 2.35f, 2.65f));
            // Orange-tinted glowing windows along front facade
            Part(t, "WinA", UnitBox, MatWarmWindow, new Vector3(1.09f, 0.42f, -0.35f), Quaternion.identity, new Vector3(0.06f, 0.34f, 0.48f));
            Part(t, "WinB", UnitBox, MatWarmWindow, new Vector3(1.09f, 0.42f, 0.35f), Quaternion.identity, new Vector3(0.06f, 0.34f, 0.48f));
            // Shipping-container control box alongside
            Part(t, "ControlContainer", UnitBox, MatDarkSteel, new Vector3(-0.15f, 0.10f, -1.48f), Quaternion.identity, new Vector3(2.10f, 0.92f, 0.78f));
            Part(t, "ContainerStripe", UnitBox, MatYellowAirlock, new Vector3(-0.15f, 0.94f, -1.48f), Quaternion.identity, new Vector3(2.14f, 0.08f, 0.82f));
        }

        public static void AddIsruTankCluster(Transform parent, Vector3 pos, float yawDeg, float scale = 1f)
        {
            EnsureReady();
            var g = new GameObject("IsruTankCluster");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            g.transform.localScale = Vector3.one * scale;
            var t = g.transform;

            Part(t, "Pad", UnitBox, MatConcretePad, Vector3.zero, Quaternion.identity, new Vector3(3.6f, 0.12f, 3.0f));
            Vector3[] tankPos = { new(-0.95f, 0.12f, -0.55f), new(-0.10f, 0.12f, -0.55f), new(0.75f, 0.12f, -0.55f), new(-0.52f, 0.12f, 0.48f) };
            for (int i = 0; i < tankPos.Length; i++)
            {
                Part(t, "TankBase_" + i, UnitCyl, MatDarkSteel, tankPos[i], Quaternion.identity, new Vector3(0.84f, 0.16f, 0.84f));
                Part(t, "SilverTank_" + i, DomedTank, MatSilverTank, tankPos[i] + new Vector3(0f, 0.14f, 0f), Quaternion.identity, new Vector3(0.76f, 2.35f + (i % 2) * 0.35f, 0.76f));
            }
            // Above-ground silver pipelines connecting tanks to equipment box
            Part(t, "PipeMain", UnitCyl, MatSilverTank, new Vector3(-1.1f, 0.65f, 0.0f), Quaternion.Euler(0f, 0f, -90f), new Vector3(0.14f, 2.3f, 0.14f));
            Part(t, "PipeCross", UnitCyl, MatSilverTank, new Vector3(0.55f, 0.55f, -0.55f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.12f, 1.4f, 0.12f));
            // White/grey equipment box
            Part(t, "EquipBox", UnitBox, MatRibbedWhiteHull, new Vector3(0.75f, 0.12f, 0.62f), Quaternion.identity, new Vector3(1.15f, 0.95f, 0.92f));
            Part(t, "EquipStatus", UnitBox, MatCoolWindow, new Vector3(0.75f, 0.75f, 1.09f), Quaternion.identity, new Vector3(0.45f, 0.16f, 0.05f));
        }

        public static void AddSolarArrayWithUmbrella(Transform parent, Vector3 pos, float yawDeg, float scale = 1f)
        {
            EnsureReady();
            var g = new GameObject("SolarArrayUmbrella");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            g.transform.localScale = Vector3.one * scale;
            var t = g.transform;

            Part(t, "Pad", UnitBox, MatConcretePad, Vector3.zero, Quaternion.identity, new Vector3(4.2f, 0.08f, 3.6f));
            // Flat dark-blue ground solar panel rows
            for (int r = -1; r <= 1; r++)
            {
                float z = r * 1.05f;
                Part(t, "PvSupport_" + r, UnitBox, MatDarkSteel, new Vector3(-0.35f, 0.08f, z), Quaternion.identity, new Vector3(2.85f, 0.28f, 0.16f));
                Part(t, "PvPanel_" + r, UnitBox, MatSolarPv, new Vector3(-0.35f, 0.42f, z), Quaternion.Euler(22f, 0f, 0f), new Vector3(2.95f, 0.06f, 0.74f));
            }
            // Tall open-lattice "flower/umbrella" circular solar tower
            Vector3 twr = new Vector3(1.38f, 0.08f, 0.0f);
            Part(t, "UmbrellaPedestal", UnitCyl, MatConcretePad, twr, Quaternion.identity, new Vector3(0.85f, 0.25f, 0.85f));
            for (int leg = 0; leg < 4; leg++)
            {
                float a = leg * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                Part(t, "LatticeLeg_" + leg, UnitCyl, MatDarkSteel,
                    twr + new Vector3(Mathf.Cos(a) * 0.20f, 0.20f, Mathf.Sin(a) * 0.20f),
                    Quaternion.identity, new Vector3(0.08f, 3.10f, 0.08f));
            }
            Part(t, "UmbrellaHub", UnitCyl, MatRibbedWhiteHull, twr + new Vector3(0f, 3.22f, 0f), Quaternion.identity, new Vector3(0.45f, 0.24f, 0.45f));
            Part(t, "UmbrellaCanopy", SolarUmbrellaDisc, MatSolarPv, twr + new Vector3(0f, 3.45f, 0f), Quaternion.Euler(14f, 0f, 0f), new Vector3(1.35f, 1.0f, 1.35f));
        }

        public static void AddWindTurbine(Transform parent, Vector3 pos, float height, float scale = 1f)
        {
            EnsureReady();
            var g = new GameObject("WindTurbineModern");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = Vector3.one * scale;
            var t = g.transform;

            Part(t, "TurbineBase", UnitCyl, MatConcretePad, Vector3.zero, Quaternion.identity, new Vector3(2.2f, 0.26f, 2.2f));
            Part(t, "TurbineMastLower", UnitCyl, MatRibbedWhiteHull, new Vector3(0f, 0.24f, 0f), Quaternion.identity, new Vector3(0.56f, height * 0.55f, 0.56f));
            Part(t, "TurbineMastUpper", UnitCyl, MatRibbedWhiteHull, new Vector3(0f, 0.24f + height * 0.55f, 0f), Quaternion.identity, new Vector3(0.40f, height * 0.45f, 0.40f));
            Part(t, "Nacelle", UnitBox, MatRibbedWhiteHull, new Vector3(0f, height, -0.18f), Quaternion.identity, new Vector3(0.58f, 0.58f, 1.48f));
            Part(t, "NacelleStripe", UnitBox, MatYellowAirlock, new Vector3(0f, height + 0.24f, -0.18f), Quaternion.identity, new Vector3(0.62f, 0.08f, 1.15f));

            // Keep WindTurbineRotor spinning about local Z (HGW-371)
            var hub = new GameObject("Wind Rotor");
            hub.transform.SetParent(t, false);
            hub.transform.localPosition = new Vector3(0f, height + 0.28f, -1.02f);
            hub.transform.localRotation = Quaternion.identity;
            hub.AddComponent<WindTurbineRotor>();
            Part(hub.transform, "NoseCone", BronzeSeedPod, MatRibbedWhiteHull, new Vector3(0f, 0f, -0.32f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(0.52f, 0.55f, 0.52f));
            for (int i = 0; i < 3; i++)
            {
                float a = 90f + i * 120f;
                var rot = Quaternion.Euler(0f, 0f, a);
                Part(hub.transform, "Blade_" + i, TurbineBlade, MatRibbedWhiteHull, Vector3.zero, rot, new Vector3(1.25f, 3.10f, 1.25f));
            }
        }

        public static void AddHescoPadAndFloodlights(Transform parent, Transform starshipRoot, Vector3 localCenter, float localHx, float localHz)
        {
            EnsureReady();
            // Elongated perimeter around the horizontal Starship: blocks along the two long sides (leave front lift & aft open)
            int perSide = 5;
            for (int side = -1; side <= 1; side += 2)
            {
                float z = localCenter.z + side * (localHz + 0.35f);
                for (int i = 0; i < perSide; i++)
                {
                    if (side > 0 && i == 2) continue; // keep crew lift / boarding path open
                    float t = (i / (float)(perSide - 1)) * 2f - 1f;
                    float x = localCenter.x + t * (localHx * 0.78f);
                    Vector3 bp = new Vector3(x, 0.0f, z);
                    Vector3 wp = parent.TransformPoint(bp);
                    if (starshipRoot != null && StarshipCommandPostMesh.InsideHullOrLift(starshipRoot, wp, 0.55f)) continue;
                    Part(parent, $"Hesco_{side}_{i}", UnitBox, MatHescoGabion, bp, Quaternion.identity, new Vector3(1.45f, 0.68f, 0.60f));
                }
            }
            // 4 corner floodlight poles just outside the hull corners, angled inward
            float px = localHx * 0.86f;
            float pz = localHz + 0.50f;
            Vector3[] corners =
            {
                new Vector3(localCenter.x - px, 0f, localCenter.z - pz),
                new Vector3(localCenter.x + px, 0f, localCenter.z - pz),
                new Vector3(localCenter.x - px, 0f, localCenter.z + pz),
                new Vector3(localCenter.x + px, 0f, localCenter.z + pz),
            };
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 fp = corners[i];
                Vector3 wp = parent.TransformPoint(fp);
                if (starshipRoot != null && StarshipCommandPostMesh.InsideHullOrLift(starshipRoot, wp, 0.55f)) continue;
                Vector3 inward = localCenter - fp; inward.y = 0f;
                Quaternion rot = inward.sqrMagnitude > 0.001f ? Quaternion.LookRotation(inward.normalized, Vector3.up) : Quaternion.identity;
                Part(parent, "FloodPole_" + i, UnitCyl, MatDarkSteel, fp, Quaternion.identity, new Vector3(0.13f, 4.2f, 0.13f));
                Part(parent, "FloodHead_" + i, UnitBox, MatDarkSteel, fp + new Vector3(0f, 4.05f, 0f), rot, new Vector3(0.80f, 0.30f, 0.22f));
                Part(parent, "FloodLamp_" + i, UnitBox, MatCoolWindow, fp + new Vector3(0f, 4.02f, 0f) + rot * new Vector3(0f, 0f, 0.13f), rot, new Vector3(0.72f, 0.22f, 0.06f));
            }
        }

        public static void AddHescoPadAndFloodlights(Transform parent, float radius)
        {
            EnsureReady();
            // HESCO gabion barrier blocks around pad perimeter
            int blocks = 12;
            for (int i = 0; i < blocks; i++)
            {
                if (i == 0 || i == 6) continue; // leave rover/crew entry openings
                float a = (i / (float)blocks) * Mathf.PI * 2f;
                Vector3 bp = new Vector3(Mathf.Cos(a) * radius, 0.0f, Mathf.Sin(a) * radius);
                Part(parent, "Hesco_" + i, UnitBox, MatHescoGabion, bp, Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f), new Vector3(0.65f, 0.72f, 1.55f));
            }
            // 4 tall industrial stadium floodlight poles
            for (int i = 0; i < 4; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 0.5f;
                Vector3 fp = new Vector3(Mathf.Cos(a) * (radius + 0.35f), 0f, Mathf.Sin(a) * (radius + 0.35f));
                Quaternion rot = Quaternion.LookRotation(-fp.normalized, Vector3.up);
                Part(parent, "FloodPole_" + i, UnitCyl, MatDarkSteel, fp, Quaternion.identity, new Vector3(0.14f, 4.4f, 0.14f));
                Part(parent, "FloodHead_" + i, UnitBox, MatDarkSteel, fp + new Vector3(0f, 4.25f, 0f), rot, new Vector3(0.85f, 0.32f, 0.24f));
                Part(parent, "FloodLamp_" + i, UnitBox, MatCoolWindow, fp + new Vector3(0f, 4.22f, 0f) + rot * new Vector3(0f, 0f, 0.14f), rot, new Vector3(0.76f, 0.24f, 0.06f));
            }
        }

        // ══════════════════════════════════════════════════════════════════════════
        // STAGE 2: AGE II — INDUSTRIAL EXPANSION COMPOSITES
        // ══════════════════════════════════════════════════════════════════════════

        public static void AddPrintedEggPod(Transform parent, Vector3 pos, float yawDeg, float scale = 1f, bool withTunnel = false)
        {
            EnsureReady();
            var g = new GameObject("PrintedEggPod");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            g.transform.localScale = Vector3.one * scale;
            var t = g.transform;

            // Circular concrete base
            Part(t, "ConcreteBase", UnitCyl, MatConcretePad, Vector3.zero, Quaternion.identity, new Vector3(2.45f, 0.18f, 2.45f));
            // 3D-printed ribbed tan/sand tapered egg/bullet pod
            Part(t, "EggShell", RibbedEggPod, MatPrintedRegolith, new Vector3(0f, 0.16f, 0f), Quaternion.identity, new Vector3(1.08f, 1.25f, 1.08f));
            // Tall vertical oval glowing windows showing 3 lit green hydroponic interior floors
            for (int w = 0; w < 3; w++)
            {
                float a = w * 120f + 35f;
                float rad = a * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
                Quaternion q = Quaternion.LookRotation(dir, Vector3.up);
                // Frame + 3 glowing green hydroponic floor bands
                Part(t, "WinFrame_" + w, UnitBox, MatDarkSteel, dir * 0.96f + new Vector3(0f, 0.58f, 0f), q, new Vector3(0.46f, 1.85f, 0.14f));
                for (int fl = 0; fl < 3; fl++)
                    Part(t, $"HydroFloor_{w}_{fl}", UnitBox, MatHydroponicGlow, dir * 1.01f + new Vector3(0f, 0.68f + fl * 0.58f, 0f), q, new Vector3(0.36f, 0.42f, 0.08f));
            }
            // Yellow arched airlock door on +Z
            Part(t, "DoorArch", QuonsetArch, MatYellowAirlock, new Vector3(0f, 0.16f, 1.05f), Quaternion.identity, new Vector3(0.76f, 1.48f, 0.24f));
            Part(t, "DoorLeaf", UnitBox, MatDarkSteel, new Vector3(0f, 0.18f, 1.14f), Quaternion.identity, new Vector3(0.52f, 0.88f, 0.08f));

            if (withTunnel)
            {
                Part(t, "PressurizedTunnel", UnitCyl, MatWalkwayWhite, new Vector3(0.95f, 0.58f, 0f), Quaternion.Euler(0f, 0f, -90f), new Vector3(0.72f, 1.65f, 0.72f));
                Part(t, "TunnelCollar", UnitCyl, MatDarkSteel, new Vector3(1.75f, 0.58f, 0f), Quaternion.Euler(0f, 0f, -90f), new Vector3(0.80f, 0.14f, 0.80f));
            }
        }

        public static void AddKilopowerTower(Transform parent, Vector3 pos, float yawDeg, float scale = 1f, bool twin = false)
        {
            EnsureReady();
            var g = new GameObject("KilopowerNuclearTower");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            g.transform.localScale = Vector3.one * scale;
            var t = g.transform;

            Part(t, "Pad", UnitCyl, MatConcretePad, Vector3.zero, Quaternion.identity, new Vector3(4.6f, 0.18f, 4.6f));

            void OneTower(Vector3 off, float h, float r)
            {
                Part(t, "CorePedestal", UnitCyl, MatDarkSteel, off + new Vector3(0f, 0.16f, 0f), Quaternion.identity, new Vector3(1.05f, 0.85f, 1.05f));
                // Tall dark central pillar
                Part(t, "CentralPillar", UnitCyl, MatDarkSteel, off + new Vector3(0f, 0.95f, 0f), Quaternion.identity, new Vector3(0.52f, h, 0.52f));
                // Flared neck collar
                Part(t, "NeckFlare", UnitCyl, MatRibbedWhiteHull, off + new Vector3(0f, 0.95f + h - 0.35f, 0f), Quaternion.identity, new Vector3(0.95f, 0.40f, 0.95f));
                // Wide flat circular mushroom radiator canopy + bright warm yellow-orange emissive underside glow
                Part(t, "RadiatorTop", KilopowerCanopyTop, MatDarkSteel, off + new Vector3(0f, 0.95f + h, 0f), Quaternion.identity, new Vector3(r, 1.2f, r));
                Part(t, "RadiatorGlowUnderside", KilopowerCanopyUnder, MatKilopowerGlow, off + new Vector3(0f, 0.92f + h, 0f), Quaternion.identity, new Vector3(r * 0.96f, 1.0f, r * 0.96f));
                Part(t, "RadiatorRim", UnitCyl, MatDarkSteel, off + new Vector3(0f, 0.92f + h, 0f), Quaternion.identity, new Vector3(r * 2.02f, 0.08f, r * 2.02f));
            }

            if (!twin)
            {
                OneTower(new Vector3(-0.35f, 0f, 0f), 3.35f, 1.85f);
            }
            else
            {
                OneTower(new Vector3(-0.95f, 0f, -0.35f), 3.85f, 1.65f);
                OneTower(new Vector3(0.85f, 0f, 0.45f), 3.20f, 1.45f);
            }

            // Metal lattice transmission frame beside the reactor
            Vector3 lp = new Vector3(1.55f, 0.16f, -0.85f);
            for (int c = 0; c < 4; c++)
            {
                float a = c * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                Part(t, "TransLeg_" + c, UnitCyl, MatDarkSteel, lp + new Vector3(Mathf.Cos(a) * 0.22f, 0f, Mathf.Sin(a) * 0.22f), Quaternion.identity, new Vector3(0.07f, 2.85f, 0.07f));
            }
            Part(t, "TransCrossArm", UnitBox, MatDarkSteel, lp + new Vector3(0f, 2.55f, 0f), Quaternion.identity, new Vector3(1.35f, 0.10f, 0.14f));
            Part(t, "TransInsulatorL", UnitCyl, MatKilopowerGlow, lp + new Vector3(-0.55f, 2.62f, 0f), Quaternion.identity, new Vector3(0.14f, 0.22f, 0.14f));
            Part(t, "TransInsulatorR", UnitCyl, MatKilopowerGlow, lp + new Vector3(0.55f, 2.62f, 0f), Quaternion.identity, new Vector3(0.14f, 0.22f, 0.14f));
        }

        public static void AddPropellantAndO2Plant(Transform parent, Vector3 pos, float yawDeg, float scale = 1f)
        {
            EnsureReady();
            var g = new GameObject("PropellantO2Plant");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            g.transform.localScale = Vector3.one * scale;
            var t = g.transform;

            Part(t, "Pad", UnitBox, MatConcretePad, Vector3.zero, Quaternion.identity, new Vector3(4.8f, 0.14f, 4.2f));
            // Tall weathered white vertical cylindrical propellant/water tanks with horizontal panel seams on dark circular bases
            for (int i = 0; i < 3; i++)
            {
                Vector3 tp = new Vector3(-1.45f + i * 1.05f, 0.14f, -1.05f);
                Part(t, "DarkBase_" + i, UnitCyl, MatDarkSteel, tp, Quaternion.identity, new Vector3(0.96f, 0.24f, 0.96f));
                Part(t, "VertTank_" + i, DomedTank, MatRibbedWhiteHull, tp + new Vector3(0f, 0.22f, 0f), Quaternion.identity, new Vector3(0.88f, 3.15f + (i == 1 ? 0.45f : 0f), 0.88f));
                Part(t, "SeamRing_" + i, UnitCyl, MatDarkSteel, tp + new Vector3(0f, 1.45f, 0f), Quaternion.identity, new Vector3(0.91f, 0.06f, 0.91f));
            }
            // Massive horizontal foil-insulated O2 tank
            Part(t, "O2SaddleL", UnitBox, MatDarkSteel, new Vector3(-1.05f, 0.14f, 0.65f), Quaternion.identity, new Vector3(0.32f, 0.68f, 1.10f));
            Part(t, "O2SaddleR", UnitBox, MatDarkSteel, new Vector3(0.55f, 0.14f, 0.65f), Quaternion.identity, new Vector3(0.32f, 0.68f, 1.10f));
            Part(t, "O2FoilTank", UnitCyl, MatFoilInsulation, new Vector3(-1.55f, 1.18f, 0.65f), Quaternion.Euler(0f, 0f, -90f), new Vector3(1.32f, 2.75f, 1.32f));
            // White boxy industrial intake fan unit with dark wire grille
            Part(t, "IntakeFanBox", UnitBox, MatRibbedWhiteHull, new Vector3(1.55f, 0.14f, 0.55f), Quaternion.identity, new Vector3(1.10f, 1.42f, 1.32f));
            Part(t, "IntakeGrille", UnitBox, MatDarkSteel, new Vector3(2.11f, 0.34f, 0.55f), Quaternion.identity, new Vector3(0.06f, 0.95f, 0.95f));
            // Dense silver piping + elevated walkway
            Part(t, "PipeRun1", UnitCyl, MatSilverTank, new Vector3(-1.45f, 0.95f, -0.15f), Quaternion.Euler(0f, 0f, -90f), new Vector3(0.16f, 2.85f, 0.16f));
            Part(t, "PipeRun2", UnitCyl, MatSilverTank, new Vector3(-1.45f, 0.72f, -0.35f), Quaternion.Euler(0f, 0f, -90f), new Vector3(0.12f, 2.85f, 0.12f));
            Part(t, "Catwalk", UnitBox, MatDarkSteel, new Vector3(-0.25f, 1.92f, 0.65f), Quaternion.identity, new Vector3(2.65f, 0.08f, 0.52f));
        }

        // ══════════════════════════════════════════════════════════════════════════
        // STAGE 3: AGE III — DOMED SETTLEMENTS & AGRICULTURE COMPOSITES
        // ══════════════════════════════════════════════════════════════════════════

        public static void AddInterconnectedWhiteDomes(Transform parent, Vector3 pos, float yawDeg, float scale = 1f)
        {
            EnsureReady();
            var g = new GameObject("InterconnectedWhiteDomes");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            g.transform.localScale = Vector3.one * scale;
            var t = g.transform;

            Part(t, "Pad", UnitCyl, MatConcretePad, Vector3.zero, Quaternion.identity, new Vector3(5.6f, 0.14f, 5.6f));
            // Primary stark-white pressurized dome
            Part(t, "MainCollar", UnitCyl, MatDarkSteel, new Vector3(-0.55f, 0.14f, -0.20f), Quaternion.identity, new Vector3(3.35f, 0.36f, 3.35f));
            Part(t, "MainDome", PressurizedDome, MatWhiteDome, new Vector3(-0.55f, 0.45f, -0.20f), Quaternion.identity, new Vector3(1.62f, 1.72f, 1.62f));
            Part(t, "MainWinBand", UnitCyl, MatWarmWindow, new Vector3(-0.55f, 0.42f, -0.20f), Quaternion.identity, new Vector3(3.26f, 0.18f, 3.26f));

            // Secondary smooth white pressurized dome
            Part(t, "SecCollar", UnitCyl, MatDarkSteel, new Vector3(1.65f, 0.14f, 0.75f), Quaternion.identity, new Vector3(2.10f, 0.32f, 2.10f));
            Part(t, "SecDome", PressurizedDome, MatWhiteDome, new Vector3(1.65f, 0.42f, 0.75f), Quaternion.identity, new Vector3(1.02f, 1.12f, 1.02f));

            // Segmented cylindrical ground tunnel linking the two domes
            Vector3 p0 = new Vector3(-0.55f, 0.56f, -0.20f);
            Vector3 p1 = new Vector3(1.65f, 0.56f, 0.75f);
            Vector3 dir = p1 - p0;
            Quaternion q = Quaternion.LookRotation(dir.normalized, Vector3.up) * Quaternion.Euler(90f, 0f, 0f);
            Part(t, "SegmentedTunnel", UnitCyl, MatWalkwayWhite, p0, q, new Vector3(0.76f, dir.magnitude, 0.76f));
            for (int r = 1; r <= 3; r++)
            {
                Vector3 rp = Vector3.Lerp(p0, p1, r / 4f);
                Part(t, "TunnelSeg_" + r, UnitCyl, MatDarkSteel, rp, q, new Vector3(0.84f, 0.10f, 0.84f));
            }
        }

        public static void AddGeodesicHabitatDome(Transform parent, Vector3 pos, float yawDeg, float radius = 2.15f)
        {
            EnsureReady();
            var g = new GameObject("GeodesicHabitatDome");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            var t = g.transform;

            // Concrete plinth & dark metallic base ring
            Part(t, "GeoPlinth", UnitCyl, MatConcretePad, Vector3.zero, Quaternion.identity, new Vector3(radius * 2.18f, 0.22f, radius * 2.18f));
            Part(t, "GeoRing", UnitCyl, MatDarkSteel, new Vector3(0f, 0.20f, 0f), Quaternion.identity, new Vector3(radius * 2.04f, 0.24f, radius * 2.04f));
            // Interior lush green park floor + stone path + trees + low flat-roofed warm-lit modern homes
            Part(t, "ParkFloor", UnitCyl, MatParkGreen, new Vector3(0f, 0.24f, 0f), Quaternion.identity, new Vector3(radius * 1.92f, 0.16f, radius * 1.92f));
            Part(t, "StonePath", UnitBox, MatConcretePad, new Vector3(0f, 0.41f, 0f), Quaternion.identity, new Vector3(radius * 0.28f, 0.04f, radius * 1.65f));
            Part(t, "ModernHomeL", UnitBox, MatWalkwayWhite, new Vector3(-radius * 0.42f, 0.38f, -radius * 0.18f), Quaternion.identity, new Vector3(radius * 0.46f, radius * 0.34f, radius * 0.42f));
            Part(t, "ModernHomeLWin", UnitBox, MatWarmWindow, new Vector3(-radius * 0.42f, 0.46f, -radius * 0.18f + radius * 0.22f), Quaternion.identity, new Vector3(radius * 0.34f, radius * 0.14f, 0.05f));
            Part(t, "ModernHomeR", UnitBox, MatWalkwayWhite, new Vector3(radius * 0.40f, 0.38f, radius * 0.22f), Quaternion.identity, new Vector3(radius * 0.42f, radius * 0.28f, radius * 0.38f));
            Part(t, "ModernHomeRWin", UnitBox, MatWarmWindow, new Vector3(radius * 0.40f, 0.45f, radius * 0.22f - radius * 0.20f), Quaternion.identity, new Vector3(radius * 0.30f, radius * 0.12f, 0.05f));
            AddTree(t, new Vector3(radius * 0.36f, 0.36f, -radius * 0.32f), radius * 0.32f);
            AddTree(t, new Vector3(-radius * 0.32f, 0.36f, radius * 0.38f), radius * 0.28f);

            // Tinted glass geodesic panels + dark metallic triangular-strut wireframe cage
            Part(t, "GeoGlass", GeodesicGlassDome, MatGeodesicGlass, new Vector3(0f, 0.40f, 0f), Quaternion.identity, new Vector3(radius, radius * 0.96f, radius));
            Part(t, "GeoStruts", GeodesicStrutCage, MatDarkSteel, new Vector3(0f, 0.40f, 0f), Quaternion.identity, new Vector3(radius, radius * 0.96f, radius));

            // Segmented white entry airlock tunnel
            Part(t, "EntryTunnel", UnitCyl, MatWalkwayWhite, new Vector3(0f, 0.56f, radius * 0.92f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.76f, 0.95f, 0.76f));
            Part(t, "EntryFrame", UnitBox, MatYellowAirlock, new Vector3(0f, 0.20f, radius * 0.92f + 0.94f), Quaternion.identity, new Vector3(0.84f, 0.92f, 0.12f));
        }

        public static void AddHydroponicGreenhouse(Transform parent, Vector3 pos, float yawDeg, float scale = 1f)
        {
            EnsureReady();
            var g = new GameObject("HydroponicGreenhouse");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            g.transform.localScale = Vector3.one * scale;
            var t = g.transform;

            Part(t, "Pad", UnitBox, MatConcretePad, Vector3.zero, Quaternion.identity, new Vector3(4.6f, 0.14f, 3.8f));
            // Twin arched commercial greenhouse bays with bright white LED grow-light glow & visible green shelving rows
            float[] bayZ = { -0.88f, 0.88f };
            for (int b = 0; b < 2; b++)
            {
                float z = bayZ[b];
                Part(t, "BayWall_" + b, UnitBox, MatRibbedWhiteHull, new Vector3(0f, 0.14f, z), Quaternion.identity, new Vector3(4.05f, 0.28f, 1.48f));
                // Glowing white LED vaulted ceiling + green shelving rows
                Part(t, "BayLedGlow_" + b, ArchedGreenhouseBay, MatCoolWindow, new Vector3(0f, 0.40f, z), Quaternion.Euler(0f, 90f, 0f), new Vector3(1.38f, 1.85f, 3.92f));
                Part(t, "GreenShelfA_" + b, UnitBox, MatParkGreen, new Vector3(0f, 0.42f, z - 0.34f), Quaternion.identity, new Vector3(3.55f, 0.45f, 0.32f));
                Part(t, "GreenShelfB_" + b, UnitBox, MatParkGreen, new Vector3(0f, 0.42f, z + 0.34f), Quaternion.identity, new Vector3(3.55f, 0.45f, 0.32f));
                // Dark arched steel structural ribs
                for (int r = -2; r <= 2; r++)
                    Part(t, $"BayRib_{b}_{r}", ArchedGreenhouseBay, MatDarkSteel, new Vector3(r * 0.92f, 0.38f, z), Quaternion.Euler(0f, 90f, 0f), new Vector3(1.48f, 1.98f, 0.10f));
            }
        }

        // ══════════════════════════════════════════════════════════════════════════
        // STAGE 4: AGE IV-V — MARTIAN METROPOLIS & LIVING WORLD COMPOSITES
        // ══════════════════════════════════════════════════════════════════════════

        public static void AddBronzeCivicPod(Transform parent, Vector3 pos, float yawDeg, float scale = 1f, bool withWalkways = true)
        {
            EnsureReady();
            var g = new GameObject("BronzeCivicPod");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            g.transform.localScale = Vector3.one * scale;
            var t = g.transform;

            // Sculpted stone/concrete plaza plinth
            Part(t, "CivicPlaza", UnitCyl, MatConcretePad, Vector3.zero, Quaternion.identity, new Vector3(4.6f, 0.20f, 4.6f));
            // Metallic bronze/gold pointed seed/teardrop pod building
            Part(t, "BronzeSeedHull", BronzeSeedPod, MatBronzePod, new Vector3(0f, 0.18f, 0f), Quaternion.identity, new Vector3(3.15f, 4.85f, 2.55f));
            // Warm glowing organic curved window bands wrapping the seed pod
            Part(t, "OrganicWinLow", UnitCyl, MatWarmWindow, new Vector3(0f, 1.10f, 0f), Quaternion.identity, new Vector3(3.26f, 0.44f, 2.66f));
            Part(t, "OrganicWinMid", UnitCyl, MatWarmWindow, new Vector3(0f, 2.25f, 0f), Quaternion.identity, new Vector3(2.86f, 0.38f, 2.32f));
            Part(t, "OrganicWinHigh", UnitCyl, MatWarmWindow, new Vector3(0f, 3.25f, 0f), Quaternion.identity, new Vector3(1.96f, 0.28f, 1.60f));
            // Dark architectural spine fin
            Part(t, "SpineFin", UnitBox, MatDarkSteel, new Vector3(0f, 0.25f, 0f), Quaternion.identity, new Vector3(0.18f, 4.55f, 2.74f));

            if (withWalkways)
            {
                // Elevated white/light-gray tubular walkways on sleek pylons
                Part(t, "WalkwayL", UnitCyl, MatWalkwayWhite, new Vector3(-2.65f, 1.48f, 0f), Quaternion.Euler(0f, 0f, -90f), new Vector3(0.58f, 2.15f, 0.58f));
                Part(t, "WalkwayPylonL", UnitCyl, MatDarkSteel, new Vector3(-2.35f, 0.18f, 0f), Quaternion.identity, new Vector3(0.22f, 1.25f, 0.22f));
                Part(t, "WalkwayR", UnitCyl, MatWalkwayWhite, new Vector3(0.55f, 1.48f, 0f), Quaternion.Euler(0f, 0f, -90f), new Vector3(0.58f, 2.15f, 0.58f));
                Part(t, "WalkwayPylonR", UnitCyl, MatDarkSteel, new Vector3(2.35f, 0.18f, 0f), Quaternion.identity, new Vector3(0.22f, 1.25f, 0.22f));
            }
        }

        public static void AddMetropolisSkyscraper(Transform parent, Vector3 pos, float yawDeg, float width, float height, bool cylindrical)
        {
            EnsureReady();
            var g = new GameObject("MetropolisSkyscraper");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            var t = g.transform;

            // Dark podium base
            Part(t, "Podium", UnitBox, MatConcretePad, Vector3.zero, Quaternion.identity, new Vector3(width * 1.38f, 0.32f, width * 1.38f));
            Part(t, "LobbyGlass", UnitBox, MatWarmWindow, new Vector3(0f, 0.32f, 0f), Quaternion.identity, new Vector3(width * 1.06f, 0.65f, width * 1.06f));

            if (cylindrical)
            {
                // Sleek dark charcoal/deep-navy cylindrical skyscraper with crisp glowing horizontal window bands
                Part(t, "CylLower", UnitCyl, MatSkyscraperDark, new Vector3(0f, 0.30f, 0f), Quaternion.identity, new Vector3(width, height * 0.68f, width));
                Part(t, "CylUpper", UnitCyl, MatSkyscraperDark, new Vector3(0f, 0.30f + height * 0.68f, 0f), Quaternion.identity, new Vector3(width * 0.78f, height * 0.32f, width * 0.78f));
                Part(t, "SkyGardenRing", UnitCyl, MatParkGreen, new Vector3(0f, 0.30f + height * 0.67f, 0f), Quaternion.identity, new Vector3(width * 0.96f, 0.18f, width * 0.96f));
                Part(t, "CrownLight", UnitCyl, MatCoolWindow, new Vector3(0f, 0.30f + height, 0f), Quaternion.identity, new Vector3(width * 0.62f, 0.22f, width * 0.62f));
                Part(t, "Spire", UnitCyl, MatDarkSteel, new Vector3(0f, 0.50f + height, 0f), Quaternion.identity, new Vector3(0.14f, 1.35f, 0.14f));
            }
            else
            {
                // Stepped/tiered dark architectural skyscraper
                Part(t, "Tier1", UnitBox, MatSkyscraperDark, new Vector3(0f, 0.30f, 0f), Quaternion.identity, new Vector3(width, height * 0.52f, width * 0.92f));
                Part(t, "Terrace1", UnitBox, MatParkGreen, new Vector3(0f, 0.30f + height * 0.52f, 0f), Quaternion.identity, new Vector3(width * 0.96f, 0.16f, width * 0.88f));
                Part(t, "Tier2", UnitBox, MatSkyscraperDark, new Vector3(0f, 0.30f + height * 0.52f, 0f), Quaternion.identity, new Vector3(width * 0.78f, height * 0.32f, width * 0.74f));
                Part(t, "Tier3", UnitBox, MatSkyscraperDark, new Vector3(0f, 0.30f + height * 0.84f, 0f), Quaternion.identity, new Vector3(width * 0.56f, height * 0.16f, width * 0.54f));
                // Crisp glowing horizontal accent bands (warm-white & cool-white)
                int bands = Mathf.Clamp(Mathf.RoundToInt(height / 1.55f), 2, 6);
                for (int b = 0; b < bands; b++)
                {
                    float by = 1.25f + b * ((height - 1.5f) / bands);
                    float wScale = by < height * 0.54f ? 1.03f : (by < height * 0.85f ? 0.81f : 0.59f);
                    Part(t, "GlowBand_" + b, UnitBox, (b % 2 == 0) ? MatWarmWindow : MatCoolWindow,
                        new Vector3(0f, by, 0f), Quaternion.identity, new Vector3(width * wScale, 0.16f, width * 0.92f * wScale));
                }
                Part(t, "CrownCap", UnitBox, MatDarkSteel, new Vector3(0f, 0.30f + height, 0f), Quaternion.identity, new Vector3(width * 0.60f, 0.14f, width * 0.58f));
            }
        }
    }
}
