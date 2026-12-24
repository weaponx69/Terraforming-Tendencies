using System.Collections.Generic;
using GameDevTV.RTS.Utilities;
using UnityEngine;

namespace GameDevTV.RTS.Units
{
    /// <summary>
    /// High-detail hard-sci-fi Mars Rodriguez-well / subsurface ice-core thermal drill & melt-water
    /// extraction rig for the Water Ice Aquifer. Multi-submesh PBR geometry sitting on y = 0 inside
    /// a single colony hex (~3.4 m square footprint, ~3.6 m crown height).
    /// </summary>
    public static class WaterIceAquiferMeshBuilder
    {
        public const int SubSteel = 0;
        public const int SubGunmetal = 1;
        public const int SubThermalWhite = 2;
        public const int SubCopperFoil = 3;
        public const int SubNavy = 4;
        public const int SubHazardOrange = 5;
        public const int SubChrome = 6;
        public const int SubDarkMatte = 7;
        public const int SubWaterGlass = 8;
        public const int SubAmberBeacon = 9;
        public const int SubCount = 10;

        static readonly Color NavyColor = new Color(0.078f, 0.145f, 0.290f);
        static readonly Color OrangeColor = new Color(0.902f, 0.408f, 0.157f);

        static Mesh cachedMesh;
        static Material[] cachedMaterials;
        static Texture2D steelPanelTex;
        static Texture2D thermalPanelTex;

        public static Mesh SharedMesh
        {
            get
            {
                if (cachedMesh == null)
                {
                    cachedMesh = Create();
                    cachedMesh.name = "WaterIceAquifer";
                }
                return cachedMesh;
            }
        }

        public static Material[] SharedMaterials
        {
            get
            {
                if (cachedMaterials != null && cachedMaterials.Length == SubCount && cachedMaterials[0] != null)
                    return cachedMaterials;

                var steel = Lit("AquiferWeatheredSteel", new Color(0.72f, 0.75f, 0.78f), 0.78f, 0.50f);
                ApplyTexture(steel, SteelPanelTexture());

                var thermal = Lit("AquiferThermalWhite", new Color(0.87f, 0.85f, 0.82f), 0.08f, 0.44f);
                ApplyTexture(thermal, ThermalPanelTexture());

                cachedMaterials = new[]
                {
                    steel,
                    Lit("AquiferDarkGunmetal", new Color(0.18f, 0.20f, 0.23f), 0.84f, 0.42f),
                    thermal,
                    Lit("AquiferCopperFoil", new Color(0.80f, 0.54f, 0.19f), 0.88f, 0.64f),
                    Lit("AquiferNavy", NavyColor, 0.30f, 0.48f),
                    Lit("AquiferHazardOrange", OrangeColor, 0.22f, 0.42f),
                    Lit("AquiferChrome", new Color(0.84f, 0.87f, 0.90f), 0.92f, 0.78f),
                    Lit("AquiferDarkMatte", new Color(0.10f, 0.11f, 0.13f), 0.18f, 0.22f),
                    Lit("AquiferWaterGlass", new Color(0.08f, 0.20f, 0.30f), 0.15f, 0.92f, new Color(0.14f, 0.66f, 0.88f) * 0.85f),
                    Lit("AquiferAmberBeacon", OrangeColor, 0.10f, 0.70f, new Color(1.0f, 0.48f, 0.10f) * 1.4f),
                };
                return cachedMaterials;
            }
        }

        /// <summary>Swap the placeholder or legacy mesh for the hard-sci-fi PBR drill rig mesh and materials.</summary>
        public static void Apply(GameObject root)
        {
            if (root == null) return;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter == null) continue;
                string n = filter.gameObject.name;
                if (n.IndexOf("Placeholder", System.StringComparison.OrdinalIgnoreCase) < 0
                    && n.IndexOf("Aquifer Mesh", System.StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                filter.sharedMesh = SharedMesh;
                filter.transform.localPosition = Vector3.zero;
                filter.transform.localRotation = Quaternion.identity;
                filter.transform.localScale = Vector3.one;
                filter.gameObject.name = "Aquifer Mesh";

                var renderer = filter.GetComponent<MeshRenderer>();
                if (renderer != null)
                {
                    var mats = SharedMaterials;
                    if (mats != null && mats.Length == SubCount)
                        renderer.sharedMaterials = mats;
                }
            }
        }

        static void ApplyTexture(Material mat, Texture2D tex)
        {
            if (mat == null || tex == null) return;
            if (mat.HasProperty("_UnlitColorMap")) mat.SetTexture("_UnlitColorMap", tex);
            else if (mat.HasProperty("_BaseColorMap")) mat.SetTexture("_BaseColorMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_UnlitColor")) mat.SetColor("_UnlitColor", Color.white);
            else if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        }

        static Texture2D SteelPanelTexture()
        {
            if (steelPanelTex != null) return steelPanelTex;
            const int w = 128, h = 128;
            steelPanelTex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                name = "AquiferSteelPanels"
            };
            var px = new Color[w * h];
            var baseC = new Color(0.73f, 0.75f, 0.78f);
            var dustC = new Color(0.58f, 0.36f, 0.24f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                float v = y / (float)h;
                float grain = (Mathf.PerlinNoise(u * 22f, v * 22f) - 0.5f) * 0.08f;
                float streak = (Mathf.PerlinNoise(u * 6f, v * 30f) - 0.5f) * 0.05f;
                bool seamH = Mathf.Abs(Mathf.Repeat(v * 4f, 1f) - 0.5f) > 0.47f;
                bool seamV = Mathf.Abs(Mathf.Repeat(u * 4f, 1f) - 0.5f) > 0.475f;
                float seam = (seamH || seamV) ? -0.10f : 0f;
                bool rivet = Mathf.Repeat(u * 16f, 1f) < 0.07f && Mathf.Repeat(v * 16f, 1f) < 0.07f;
                float riv = rivet ? -0.09f : 0f;
                float dustMask = Mathf.Clamp01((0.28f - v) * 2.2f) * Mathf.PerlinNoise(u * 10f + 3f, v * 10f + 7f) * 0.35f;
                float g = Mathf.Clamp(1f + grain + streak + seam + riv, 0.76f, 1.08f);
                px[y * w + x] = Color.Lerp(baseC * g, dustC, dustMask);
                px[y * w + x].a = 1f;
            }
            steelPanelTex.SetPixels(px);
            steelPanelTex.Apply(false, true);
            return steelPanelTex;
        }

        static Texture2D ThermalPanelTexture()
        {
            if (thermalPanelTex != null) return thermalPanelTex;
            const int w = 128, h = 128;
            thermalPanelTex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                name = "AquiferThermalCladding"
            };
            var px = new Color[w * h];
            var baseC = new Color(0.88f, 0.86f, 0.83f);
            var dustC = new Color(0.64f, 0.40f, 0.27f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                float v = y / (float)h;
                float weave = (Mathf.PerlinNoise(u * 28f, v * 28f) - 0.5f) * 0.045f;
                bool seam = Mathf.Abs(Mathf.Repeat(v * 3f, 1f) - 0.5f) > 0.48f
                         || Mathf.Abs(Mathf.Repeat(u * 6f, 1f) - 0.5f) > 0.485f;
                float s = seam ? -0.07f : 0f;
                float dustMask = Mathf.Clamp01((0.22f - v) * 2.0f) * Mathf.PerlinNoise(u * 9f + 1f, v * 9f + 5f) * 0.28f;
                float g = Mathf.Clamp(1f + weave + s, 0.84f, 1.05f);
                px[y * w + x] = Color.Lerp(baseC * g, dustC, dustMask);
                px[y * w + x].a = 1f;
            }
            thermalPanelTex.SetPixels(px);
            thermalPanelTex.Apply(false, true);
            return thermalPanelTex;
        }

        static Material Lit(string name, Color c, float metallic, float smooth, Color? emission = null)
        {
            var m = TTShader.CreateLit(name);
            if (m == null) return null;
            m.enableInstancing = false;
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            else if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (emission.HasValue && emission.Value.maxColorComponent > 0.001f && m.HasProperty("_EmissiveColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissiveColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            return m;
        }

        public static Mesh Create()
        {
            var d = new MeshDraft(SubCount);

            BuildFoundationAndSkid(d);
            BuildOutriggersAndStairs(d);
            BuildWellheadAndBOP(d);
            BuildLatticeDerrickAndCrown(d);
            BuildMeltWaterTankAndPiping(d);
            BuildControlCabin(d);
            BuildHeatExchangerAndWinch(d);
            BuildPipeRack(d);

            return d.ToMesh("WaterIceAquifer");
        }

        static void BuildFoundationAndSkid(MeshDraft d)
        {
            // Beveled square foundation pad sitting cleanly on y = 0 (matches neighboring hex pads, <= 1.82m half-extent).
            d.AddChamferedBox(SubGunmetal, new Vector3(0f, 0.035f, 0f), new Vector3(3.32f, 0.07f, 3.16f), 0.04f);
            d.AddBox(SubSteel, new Vector3(0f, 0.08f, 0f), new Vector3(3.04f, 0.03f, 2.86f));

            // Twin longitudinal heavy I-beam skid rails along X.
            for (int sz = -1; sz <= 1; sz += 2)
            {
                float z = sz * 0.92f;
                // Bottom flange, web, top flange.
                d.AddBox(SubGunmetal, new Vector3(0f, 0.11f, z), new Vector3(2.94f, 0.03f, 0.18f));
                d.AddBox(SubGunmetal, new Vector3(0f, 0.16f, z), new Vector3(2.90f, 0.08f, 0.07f));
                d.AddBox(SubSteel, new Vector3(0f, 0.21f, z), new Vector3(2.94f, 0.03f, 0.18f));
                // End sled upturned skids.
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    d.AddOrientedBox(SubGunmetal, new Vector3(sx * 1.50f, 0.16f, z),
                        Quaternion.Euler(0f, 0f, sx * 28f), new Vector3(0.18f, 0.08f, 0.16f));
                }
            }

            // Cross I-beams tying the sled together.
            float[] crossX = { -1.32f, -0.62f, 0f, 0.62f, 1.32f };
            foreach (float x in crossX)
                d.AddBox(SubGunmetal, new Vector3(x, 0.16f, 0f), new Vector3(0.10f, 0.09f, 1.88f));

            // Non-slip dark grated work deck with steel perimeter kick-plate.
            d.AddBox(SubDarkMatte, new Vector3(0f, 0.225f, 0f), new Vector3(2.86f, 0.035f, 1.78f));
            d.AddBox(SubSteel, new Vector3(0f, 0.255f, -0.90f), new Vector3(2.88f, 0.04f, 0.04f));
            d.AddBox(SubSteel, new Vector3(0f, 0.255f, 0.90f), new Vector3(2.88f, 0.04f, 0.04f));
            d.AddBox(SubSteel, new Vector3(-1.44f, 0.255f, 0f), new Vector3(0.04f, 0.04f, 1.84f));
            d.AddBox(SubSteel, new Vector3(1.44f, 0.255f, 0f), new Vector3(0.04f, 0.04f, 1.84f));

            // Hazard orange deck corner bumper stripes.
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    d.AddBox(SubHazardOrange, new Vector3(sx * 1.36f, 0.258f, sz * 0.91f), new Vector3(0.22f, 0.042f, 0.048f));
        }

        static void BuildOutriggersAndStairs(MeshDraft d)
        {
            // 4 articulated corner hydraulic leveling outriggers planted flush on y = 0.
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector3 hip = new Vector3(sx * 1.30f, 0.22f, sz * 0.94f);
                Vector3 knee = new Vector3(sx * 1.50f, 0.34f, sz * 1.24f);
                Vector3 foot = new Vector3(sx * 1.50f, 0.04f, sz * 1.24f);

                // Pivot bracket + angled boom arm.
                d.AddBox(SubGunmetal, hip, new Vector3(0.16f, 0.14f, 0.14f));
                d.AddBeam(SubSteel, hip, knee, 0.085f);

                // Vertical hydraulic jack cylinder (upper barrel + chrome piston + orange top cap + round footpad).
                d.AddCylinder(SubGunmetal, new Vector3(knee.x, 0.26f, knee.z), 0.068f, 0.068f, 0.24f, 16, Vector3.up);
                d.AddCylinder(SubHazardOrange, new Vector3(knee.x, 0.39f, knee.z), 0.072f, 0.065f, 0.045f, 16, Vector3.up);
                d.AddCylinder(SubChrome, new Vector3(knee.x, 0.10f, knee.z), 0.042f, 0.042f, 0.14f, 16, Vector3.up);
                d.AddCylinder(SubDarkMatte, foot, 0.145f, 0.125f, 0.055f, 18, Vector3.up);
                d.AddCylinder(SubSteel, new Vector3(foot.x, 0.075f, foot.z), 0.09f, 0.07f, 0.03f, 16, Vector3.up);
            }

            // Front-center-left access steps (-Z side) with safety handrail.
            float stepX = -0.32f;
            d.AddBox(SubGunmetal, new Vector3(stepX, 0.10f, -1.14f), new Vector3(0.46f, 0.04f, 0.20f));
            d.AddBox(SubHazardOrange, new Vector3(stepX, 0.102f, -1.23f), new Vector3(0.46f, 0.042f, 0.03f));
            d.AddBox(SubGunmetal, new Vector3(stepX, 0.17f, -0.99f), new Vector3(0.46f, 0.04f, 0.18f));
            d.AddBox(SubHazardOrange, new Vector3(stepX, 0.172f, -1.07f), new Vector3(0.46f, 0.042f, 0.03f));
            // Step side stringers + safety rail.
            for (int s = -1; s <= 1; s += 2)
            {
                float sx = stepX + s * 0.23f;
                d.AddBeam(SubSteel, new Vector3(sx, 0.04f, -1.24f), new Vector3(sx, 0.23f, -0.90f), 0.03f);
                d.AddCylinder(SubHazardOrange, new Vector3(sx, 0.44f, -1.22f), 0.016f, 0.016f, 0.68f, 10, Vector3.up);
                d.AddCylinder(SubHazardOrange, new Vector3(sx, 0.56f, -0.92f), 0.016f, 0.016f, 0.64f, 10, Vector3.up);
                d.AddBeam(SubHazardOrange, new Vector3(sx, 0.77f, -1.22f), new Vector3(sx, 0.87f, -0.92f), 0.024f);
            }
        }

        static void BuildWellheadAndBOP(MeshDraft d)
        {
            Vector3 c = new Vector3(0.02f, 0f, -0.02f);

            // Recessed dark borehole collar pit & octagonal steel flange ring.
            d.AddCylinder(SubDarkMatte, new Vector3(c.x, 0.25f, c.z), 0.34f, 0.34f, 0.06f, 24, Vector3.up);
            d.AddCylinder(SubGunmetal, new Vector3(c.x, 0.32f, c.z), 0.42f, 0.39f, 0.16f, 12, Vector3.up);
            d.AddCylinder(SubSteel, new Vector3(c.x, 0.42f, c.z), 0.44f, 0.44f, 0.05f, 24, Vector3.up);

            // 8 hex flange bolts around the wellhead ring.
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 0.25f;
                Vector3 bp = new Vector3(c.x + Mathf.Cos(a) * 0.37f, 0.46f, c.z + Mathf.Sin(a) * 0.37f);
                d.AddCylinder(SubChrome, bp, 0.024f, 0.024f, 0.04f, 6, Vector3.up);
            }

            // Blowout Preventer (BOP) multi-stage pressure stack.
            d.AddCylinder(SubGunmetal, new Vector3(c.x, 0.56f, c.z), 0.24f, 0.24f, 0.24f, 24, Vector3.up);
            d.AddCylinder(SubNavy, new Vector3(c.x, 0.69f, c.z), 0.28f, 0.28f, 0.055f, 24, Vector3.up);
            d.AddCylinder(SubGunmetal, new Vector3(c.x, 0.79f, c.z), 0.20f, 0.22f, 0.16f, 24, Vector3.up);

            // Twin lateral BOP ram actuators with orange hydraulic end-caps.
            for (int sx = -1; sx <= 1; sx += 2)
            {
                d.AddCylinder(SubSteel, new Vector3(c.x + sx * 0.30f, 0.58f, c.z), 0.075f, 0.075f, 0.26f, 16, Vector3.right);
                d.AddCylinder(SubHazardOrange, new Vector3(c.x + sx * 0.45f, 0.58f, c.z), 0.082f, 0.078f, 0.05f, 16, Vector3.right);
            }

            // Heavy rotary drive table housing.
            d.AddChamferedBox(SubGunmetal, new Vector3(c.x, 0.94f, c.z), new Vector3(0.56f, 0.16f, 0.56f), 0.03f);
            d.AddCylinder(SubSteel, new Vector3(c.x, 1.03f, c.z), 0.19f, 0.17f, 0.05f, 24, Vector3.up);

            // Polished chrome kelly / thermal drill string descending into the wellhead.
            d.AddCylinder(SubChrome, new Vector3(c.x, 1.62f, c.z), 0.052f, 0.052f, 2.55f, 20, Vector3.up);
            // Stabilizer sleeves / thermal collars along the drill string.
            float[] collarY = { 1.18f, 1.54f, 2.56f, 2.90f };
            foreach (float cy in collarY)
                d.AddCylinder(SubGunmetal, new Vector3(c.x, cy, c.z), 0.078f, 0.078f, 0.08f, 18, Vector3.up);
        }

        static void BuildLatticeDerrickAndCrown(MeshDraft d)
        {
            Vector3 c = new Vector3(0.02f, 0f, -0.02f);
            const float yBase = 0.23f;
            const float yTop = 3.22f;
            const float halfBase = 0.42f;
            const float halfTop = 0.22f;
            const int bays = 5;

            Vector3 Corner(int ix, int iz, float t)
            {
                float h = Mathf.Lerp(halfBase, halfTop, t);
                float y = Mathf.Lerp(yBase, yTop, t);
                return new Vector3(c.x + ix * h, y, c.z + iz * h);
            }

            // 4 continuous tapered structural steel corner legs + base foot gussets.
            for (int ix = -1; ix <= 1; ix += 2)
            for (int iz = -1; iz <= 1; iz += 2)
            {
                Vector3 p0 = Corner(ix, iz, 0f);
                Vector3 p1 = Corner(ix, iz, 1f);
                d.AddBeam(SubSteel, p0, p1, 0.068f);
                d.AddBox(SubGunmetal, p0 + new Vector3(0f, 0.04f, 0f), new Vector3(0.16f, 0.08f, 0.16f));
            }

            // Horizontal tie-beams + crisp X-bracing diagonal trusses on all 4 faces across 5 bays.
            for (int b = 0; b < bays; b++)
            {
                float t0 = b / (float)bays;
                float t1 = (b + 1) / (float)bays;

                Vector3 fl0 = Corner(-1, -1, t0), fr0 = Corner(1, -1, t0), br0 = Corner(1, 1, t0), bl0 = Corner(-1, 1, t0);
                Vector3 fl1 = Corner(-1, -1, t1), fr1 = Corner(1, -1, t1), br1 = Corner(1, 1, t1), bl1 = Corner(-1, 1, t1);

                // Top horizontal collar of this bay.
                int tieSub = (b == 1 || b == 3) ? SubNavy : SubGunmetal;
                d.AddBeam(tieSub, fl1, fr1, 0.042f);
                d.AddBeam(tieSub, fr1, br1, 0.042f);
                d.AddBeam(tieSub, br1, bl1, 0.042f);
                d.AddBeam(tieSub, bl1, fl1, 0.042f);

                // Diagonal X-bracing (leave bay 0 front open for wellhead operator access).
                if (b >= 1)
                {
                    d.AddBeam(SubGunmetal, fl0, fr1, 0.028f);
                    d.AddBeam(SubGunmetal, fr0, fl1, 0.028f);
                }
                // Back, left, and right faces get full X-bracing on every bay.
                d.AddBeam(SubGunmetal, br0, bl1, 0.028f);
                d.AddBeam(SubGunmetal, bl0, br1, 0.028f);
                d.AddBeam(SubGunmetal, bl0, fl1, 0.028f);
                d.AddBeam(SubGunmetal, fl0, bl1, 0.028f);
                d.AddBeam(SubGunmetal, fr0, br1, 0.028f);
                d.AddBeam(SubGunmetal, br0, fr1, 0.028f);
            }

            // Twin vertical chrome guide rails inside the mast for the traveling top-drive carriage.
            for (int sx = -1; sx <= 1; sx += 2)
                d.AddCylinder(SubChrome, new Vector3(c.x + sx * 0.17f, 1.98f, c.z), 0.018f, 0.018f, 2.15f, 12, Vector3.up);

            // Traveling Top-Drive Rotary Head Carriage (y = 1.90..2.38).
            float tdY = 2.10f;
            d.AddChamferedBox(SubGunmetal, new Vector3(c.x, tdY, c.z), new Vector3(0.38f, 0.36f, 0.34f), 0.025f);
            d.AddBox(SubHazardOrange, new Vector3(c.x, tdY + 0.15f, c.z), new Vector3(0.40f, 0.06f, 0.36f));
            // Cooling fins on top-drive motor.
            for (int f = -2; f <= 2; f++)
                d.AddBox(SubSteel, new Vector3(c.x, tdY - 0.02f + f * 0.055f, c.z - 0.18f), new Vector3(0.30f, 0.018f, 0.05f));
            // Swivel bail & hoist lines up to crown block.
            d.AddCylinder(SubChrome, new Vector3(c.x, tdY + 0.24f, c.z), 0.075f, 0.065f, 0.10f, 16, Vector3.up);
            for (int sx = -1; sx <= 1; sx += 2)
                d.AddCylinder(SubDarkMatte, new Vector3(c.x + sx * 0.07f, 2.75f, c.z), 0.010f, 0.010f, 0.92f, 8, Vector3.up);

            // Copper-foil-wrapped vertical standpipe + curved flexible gooseneck hose into top-drive.
            float spX = c.x + 0.34f, spZ = c.z + 0.20f;
            d.AddCylinder(SubCopperFoil, new Vector3(spX, 1.30f, spZ), 0.036f, 0.036f, 2.10f, 14, Vector3.up);
            d.AddPipePath(SubDarkMatte, new[]
            {
                new Vector3(spX, 2.34f, spZ),
                new Vector3(spX + 0.08f, 2.52f, spZ - 0.04f),
                new Vector3(c.x + 0.22f, 2.58f, c.z + 0.08f),
                new Vector3(c.x + 0.16f, 2.38f, c.z + 0.04f),
                new Vector3(c.x + 0.14f, tdY + 0.12f, c.z)
            }, 0.028f, 12);

            // Twin heavy rear hydraulic derrick erection struts (anchored to rear skid).
            for (int sx = -1; sx <= 1; sx += 2)
            {
                Vector3 deckAnchor = new Vector3(c.x + sx * 0.56f, 0.26f, 0.86f);
                Vector3 mastAnchor = Corner(sx, 1, 0.45f);
                Vector3 mid = Vector3.Lerp(deckAnchor, mastAnchor, 0.56f);
                d.AddBox(SubGunmetal, deckAnchor, new Vector3(0.14f, 0.10f, 0.14f));
                d.AddCylinderBetween(SubGunmetal, deckAnchor, mid, 0.052f, 14);
                d.AddCylinderBetween(SubChrome, mid, mastAnchor, 0.032f, 14);
            }

            // Crown Block Assembly (y = 3.22..3.58).
            d.AddChamferedBox(SubSteel, new Vector3(c.x, yTop + 0.05f, c.z), new Vector3(0.68f, 0.10f, 0.64f), 0.02f);
            d.AddBox(SubNavy, new Vector3(c.x, yTop + 0.05f, c.z - 0.32f), new Vector3(0.64f, 0.06f, 0.02f));
            d.AddBox(SubNavy, new Vector3(c.x, yTop + 0.05f, c.z + 0.32f), new Vector3(0.64f, 0.06f, 0.02f));

            // Twin grooved sheave pulley wheels + side cheek plates + chrome axle.
            for (int sx = -1; sx <= 1; sx += 2)
            {
                d.AddBox(SubGunmetal, new Vector3(c.x + sx * 0.16f, yTop + 0.20f, c.z), new Vector3(0.035f, 0.24f, 0.32f));
                d.AddCylinder(SubHazardOrange, new Vector3(c.x + sx * 0.065f, yTop + 0.21f, c.z), 0.135f, 0.135f, 0.045f, 22, Vector3.right);
            }
            d.AddCylinder(SubChrome, new Vector3(c.x, yTop + 0.21f, c.z), 0.032f, 0.032f, 0.40f, 14, Vector3.right);

            // Steam-bleed exhaust stack with baffled rain cap.
            d.AddCylinder(SubSteel, new Vector3(c.x - 0.22f, yTop + 0.24f, c.z + 0.18f), 0.042f, 0.038f, 0.38f, 16, Vector3.up);
            d.AddCylinder(SubGunmetal, new Vector3(c.x - 0.22f, yTop + 0.45f, c.z + 0.18f), 0.075f, 0.025f, 0.06f, 16, Vector3.up);

            // Aviation / safety amber crown warning beacon + whip antenna.
            d.AddCylinder(SubGunmetal, new Vector3(c.x + 0.22f, yTop + 0.16f, c.z - 0.18f), 0.032f, 0.028f, 0.14f, 14, Vector3.up);
            d.AddSphere(SubAmberBeacon, new Vector3(c.x + 0.22f, yTop + 0.26f, c.z - 0.18f), 0.052f, 14, 8);
            d.AddCylinder(SubChrome, new Vector3(c.x - 0.24f, yTop + 0.42f, c.z - 0.22f), 0.008f, 0.005f, 0.65f, 8, Vector3.up);
        }

        static void BuildMeltWaterTankAndPiping(MeshDraft d)
        {
            // Horizontal domed cryo-thermal melt-water pressure vessel on the right side of the skid.
            Vector3 tc = new Vector3(0.96f, 0.78f, 0.04f);
            const float radius = 0.41f;
            const float straightLen = 1.06f;

            // Main white cryo-thermal pressure tank with true hemispherical domed end-caps along Z.
            d.AddDomedTank(SubThermalWhite, tc, radius, straightLen, Vector3.forward, 28, 7);

            // Three expedition-navy structural tension bands with steel bolt clamps.
            float[] bandZ = { -0.42f, 0.0f, 0.42f };
            foreach (float bz in bandZ)
            {
                d.AddCylinder(SubNavy, new Vector3(tc.x, tc.y, tc.z + bz), radius + 0.016f, radius + 0.016f, 0.075f, 28, Vector3.forward, false, false);
                d.AddBox(SubChrome, new Vector3(tc.x, tc.y + radius + 0.025f, tc.z + bz), new Vector3(0.08f, 0.04f, 0.06f));
            }

            // Two contoured gunmetal cradle saddles anchoring the tank to the deck.
            for (int sz = -1; sz <= 1; sz += 2)
            {
                float z = tc.z + sz * 0.42f;
                d.AddBox(SubGunmetal, new Vector3(tc.x, 0.34f, z), new Vector3(0.76f, 0.22f, 0.14f));
                d.AddBox(SubSteel, new Vector3(tc.x, 0.245f, z), new Vector3(0.84f, 0.04f, 0.20f));
                // Side cradle ribs embracing lower tank curve.
                for (int sx = -1; sx <= 1; sx += 2)
                    d.AddOrientedBox(SubGunmetal, new Vector3(tc.x + sx * 0.33f, 0.50f, z),
                        Quaternion.Euler(0f, 0f, -sx * 28f), new Vector3(0.10f, 0.26f, 0.12f));
            }

            // Front end-cap: illuminated cyan vertical water-level sight-glass gauge inside a gunmetal cage.
            float frontZ = tc.z - straightLen * 0.5f - radius * 0.88f;
            d.AddBox(SubGunmetal, new Vector3(tc.x, tc.y, frontZ), new Vector3(0.14f, 0.42f, 0.08f));
            d.AddBox(SubWaterGlass, new Vector3(tc.x, tc.y, frontZ - 0.032f), new Vector3(0.075f, 0.34f, 0.03f));
            // Sight-glass calibration guard bars.
            for (int k = -1; k <= 1; k++)
                d.AddBox(SubChrome, new Vector3(tc.x, tc.y + k * 0.10f, frontZ - 0.048f), new Vector3(0.11f, 0.015f, 0.015f));

            // Top manway access hatch + bolted collar + pressure-relief valve + orange handwheel.
            d.AddCylinder(SubSteel, new Vector3(tc.x, tc.y + radius + 0.05f, tc.z - 0.18f), 0.13f, 0.13f, 0.10f, 20, Vector3.up);
            d.AddCylinder(SubGunmetal, new Vector3(tc.x, tc.y + radius + 0.11f, tc.z - 0.18f), 0.15f, 0.14f, 0.035f, 20, Vector3.up);
            d.AddCylinder(SubChrome, new Vector3(tc.x, tc.y + radius + 0.09f, tc.z + 0.22f), 0.04f, 0.04f, 0.18f, 14, Vector3.up);
            d.AddCylinder(SubHazardOrange, new Vector3(tc.x, tc.y + radius + 0.18f, tc.z + 0.22f), 0.085f, 0.085f, 0.022f, 16, Vector3.up);

            // Copper-foil insulated heated melt-water transfer manifold from Wellhead BOP -> Melt-Water Tank.
            d.AddPipePath(SubCopperFoil, new[]
            {
                new Vector3(0.24f, 0.68f, -0.02f),
                new Vector3(0.46f, 0.68f, -0.02f),
                new Vector3(0.46f, 0.42f, -0.02f),
                new Vector3(0.58f, 0.42f, 0.16f),
                new Vector3(0.62f, 0.68f, 0.16f)
            }, 0.042f, 14);
            // Flanged couplings + orange isolation valve on the transfer line.
            d.AddCylinder(SubChrome, new Vector3(0.46f, 0.68f, -0.02f), 0.062f, 0.062f, 0.04f, 14, Vector3.right);
            d.AddCylinder(SubHazardOrange, new Vector3(0.46f, 0.56f, -0.10f), 0.065f, 0.065f, 0.02f, 14, Vector3.forward);

            // Secondary return steam/heat-exchange line from rear pump skid -> tank back dome.
            d.AddPipePath(SubCopperFoil, new[]
            {
                new Vector3(0.26f, 0.52f, 0.84f),
                new Vector3(0.96f, 0.52f, 0.84f),
                new Vector3(0.96f, 0.68f, 0.78f)
            }, 0.036f, 14);
        }

        static void BuildControlCabin(MeshDraft d)
        {
            // Chamfered insulated aerospace telemetry & control shelter on the left side of the skid.
            Vector3 cc = new Vector3(-1.00f, 0.78f, 0.04f);

            // Main chamfered white thermal body + lower navy equipment skirt.
            d.AddChamferedBox(SubThermalWhite, cc, new Vector3(0.80f, 1.08f, 1.34f), 0.06f);
            d.AddBox(SubNavy, new Vector3(cc.x, 0.36f, cc.z), new Vector3(0.82f, 0.24f, 1.36f));

            // Structural steel rib frames wrapping the shelter.
            float[] ribZ = { -0.46f, 0.04f, 0.54f };
            foreach (float rz in ribZ)
                d.AddBox(SubSteel, new Vector3(cc.x, cc.y + 0.02f, rz), new Vector3(0.83f, 1.06f, 0.045f));

            // Front (-Z) recessed dark-glass viewport with steel mullion frame & cyan interior telemetry glow.
            float frontZ = cc.z - 0.675f;
            d.AddBox(SubGunmetal, new Vector3(cc.x, 0.90f, frontZ), new Vector3(0.56f, 0.34f, 0.05f));
            d.AddBox(SubWaterGlass, new Vector3(cc.x, 0.90f, frontZ - 0.015f), new Vector3(0.46f, 0.24f, 0.03f));
            d.AddBox(SubSteel, new Vector3(cc.x, 0.90f, frontZ - 0.025f), new Vector3(0.03f, 0.26f, 0.025f));
            // Status strip below window.
            d.AddBox(SubHazardOrange, new Vector3(cc.x, 0.62f, frontZ - 0.005f), new Vector3(0.56f, 0.045f, 0.02f));

            // Left (-X) HVAC louvered intake & external power junction box.
            float leftX = cc.x - 0.41f;
            d.AddBox(SubGunmetal, new Vector3(leftX, 0.86f, 0.24f), new Vector3(0.06f, 0.42f, 0.46f));
            for (int l = -2; l <= 2; l++)
                d.AddBox(SubDarkMatte, new Vector3(leftX - 0.025f, 0.86f + l * 0.07f, 0.24f), new Vector3(0.03f, 0.028f, 0.38f));
            // Power junction box with conduit down to deck.
            d.AddBox(SubSteel, new Vector3(leftX - 0.03f, 0.72f, -0.34f), new Vector3(0.10f, 0.32f, 0.24f));
            d.AddBox(SubHazardOrange, new Vector3(leftX - 0.082f, 0.72f, -0.34f), new Vector3(0.015f, 0.10f, 0.18f));
            d.AddCylinder(SubDarkMatte, new Vector3(leftX - 0.02f, 0.42f, -0.34f), 0.024f, 0.024f, 0.36f, 10, Vector3.up);

            // Roof equipment rack + compact angled telemetry dish mast.
            float roofY = cc.y + 0.56f;
            d.AddBox(SubGunmetal, new Vector3(cc.x, roofY + 0.04f, cc.z + 0.10f), new Vector3(0.58f, 0.08f, 0.88f));
            // Angled comms dish on rear-left corner of roof.
            Vector3 mastBase = new Vector3(cc.x - 0.16f, roofY + 0.08f, cc.z + 0.36f);
            d.AddCylinder(SubSteel, mastBase + new Vector3(0f, 0.22f, 0f), 0.026f, 0.022f, 0.44f, 12, Vector3.up);
            Vector3 dishPos = mastBase + new Vector3(0f, 0.46f, 0f);
            Vector3 dishDir = new Vector3(-0.35f, 0.55f, -0.75f).normalized;
            d.AddCylinder(SubThermalWhite, dishPos, 0.22f, 0.06f, 0.07f, 20, dishDir);
            d.AddCylinder(SubGunmetal, dishPos + dishDir * 0.08f, 0.018f, 0.012f, 0.16f, 10, dishDir);
        }

        static void BuildHeatExchangerAndWinch(MeshDraft d)
        {
            // Rear-center thermal heat-exchanger / radiator condenser bank (z = +0.76).
            Vector3 hx = new Vector3(-0.08f, 0.58f, 0.78f);
            d.AddBox(SubGunmetal, new Vector3(hx.x, 0.29f, hx.z), new Vector3(0.76f, 0.12f, 0.38f));
            // Outer steel frame.
            d.AddBox(SubSteel, new Vector3(hx.x - 0.36f, hx.y, hx.z), new Vector3(0.05f, 0.56f, 0.34f));
            d.AddBox(SubSteel, new Vector3(hx.x + 0.36f, hx.y, hx.z), new Vector3(0.05f, 0.56f, 0.34f));
            d.AddBox(SubSteel, new Vector3(hx.x, hx.y + 0.27f, hx.z), new Vector3(0.76f, 0.05f, 0.34f));
            // 9 parallel dark radiator cooling fins.
            for (int i = -4; i <= 4; i++)
                d.AddBox(SubDarkMatte, new Vector3(hx.x + i * 0.075f, hx.y, hx.z), new Vector3(0.022f, 0.48f, 0.30f));

            // Twin copper-foil insulated thermal booster pumps beside heat exchanger.
            for (int k = 0; k < 2; k++)
            {
                float px = 0.36f + k * 0.16f;
                d.AddCylinder(SubCopperFoil, new Vector3(px, 0.44f, 0.78f), 0.068f, 0.068f, 0.38f, 16, Vector3.up);
                d.AddCylinder(SubGunmetal, new Vector3(px, 0.65f, 0.78f), 0.078f, 0.065f, 0.05f, 16, Vector3.up);
            }

            // Motorized drawworks winch drum with wound cable behind the drill mast.
            Vector3 winch = new Vector3(-0.34f, 0.44f, 0.38f);
            d.AddBox(SubGunmetal, new Vector3(winch.x, 0.32f, winch.z), new Vector3(0.32f, 0.16f, 0.30f));
            d.AddCylinder(SubDarkMatte, winch, 0.12f, 0.12f, 0.22f, 18, Vector3.right);
            d.AddCylinder(SubHazardOrange, new Vector3(winch.x - 0.12f, winch.y, winch.z), 0.145f, 0.145f, 0.028f, 18, Vector3.right);
            d.AddCylinder(SubHazardOrange, new Vector3(winch.x + 0.12f, winch.y, winch.z), 0.145f, 0.145f, 0.028f, 18, Vector3.right);
        }

        static void BuildPipeRack(MeshDraft d)
        {
            // Front-right spare stainless drill-pipe rack (3 racked pipe lengths in steel cradles).
            float rx = 0.92f, rz = -0.82f;
            for (int sx = -1; sx <= 1; sx += 2)
                d.AddBox(SubGunmetal, new Vector3(rx + sx * 0.36f, 0.29f, rz), new Vector3(0.06f, 0.12f, 0.24f));

            for (int i = -1; i <= 1; i++)
            {
                d.AddCylinder(SubChrome, new Vector3(rx, 0.35f, rz + i * 0.075f), 0.028f, 0.028f, 0.96f, 14, Vector3.right);
                // Threaded collar rings at ends.
                d.AddCylinder(SubGunmetal, new Vector3(rx - 0.46f, 0.35f, rz + i * 0.075f), 0.035f, 0.035f, 0.05f, 12, Vector3.right);
                d.AddCylinder(SubGunmetal, new Vector3(rx + 0.46f, 0.35f, rz + i * 0.075f), 0.035f, 0.035f, 0.05f, 12, Vector3.right);
            }
        }

        // ───────────────────────────── Self-checking outward-wound procedural mesh builder ─────────────────────────────

        sealed class MeshDraft
        {
            readonly List<Vector3> verts = new List<Vector3>(4096);
            readonly List<Vector3> normals = new List<Vector3>(4096);
            readonly List<Vector2> uvs = new List<Vector2>(4096);
            readonly List<int>[] subTris;

            public MeshDraft(int subCount)
            {
                subTris = new List<int>[subCount];
                for (int i = 0; i < subCount; i++)
                    subTris[i] = new List<int>(1024);
            }

            void AddTri(int sub, int i0, int i1, int i2, Vector3 expectedNormal)
            {
                Vector3 cross = Vector3.Cross(verts[i1] - verts[i0], verts[i2] - verts[i0]);
                var tris = subTris[sub];
                if (Vector3.Dot(cross, expectedNormal) >= 0f)
                {
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                }
                else
                {
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                }
            }

            void AddQuad(int sub, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3,
                         Vector3 n0, Vector3 n1, Vector3 n2, Vector3 n3,
                         Vector2 uv0, Vector2 uv1, Vector2 uv2, Vector2 uv3)
            {
                int i = verts.Count;
                verts.Add(p0); verts.Add(p1); verts.Add(p2); verts.Add(p3);
                normals.Add(n0); normals.Add(n1); normals.Add(n2); normals.Add(n3);
                uvs.Add(uv0); uvs.Add(uv1); uvs.Add(uv2); uvs.Add(uv3);
                Vector3 avgN = (n0 + n1 + n2 + n3).normalized;
                AddTri(sub, i, i + 1, i + 2, avgN);
                AddTri(sub, i, i + 2, i + 3, avgN);
            }

            public void AddBox(int sub, Vector3 center, Vector3 size)
            {
                AddOrientedBox(sub, center, Quaternion.identity, size);
            }

            public void AddOrientedBox(int sub, Vector3 center, Quaternion rot, Vector3 size)
            {
                Vector3 h = size * 0.5f;
                Vector3[] faceNormals =
                {
                    Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back
                };
                Vector3[] faceU =
                {
                    Vector3.forward, Vector3.back, Vector3.right, Vector3.right, Vector3.left, Vector3.right
                };
                Vector3[] faceV =
                {
                    Vector3.up, Vector3.up, Vector3.forward, Vector3.back, Vector3.up, Vector3.up
                };

                for (int f = 0; f < 6; f++)
                {
                    Vector3 ln = faceNormals[f];
                    Vector3 lu = faceU[f];
                    Vector3 lv = faceV[f];
                    float extN = Mathf.Abs(Vector3.Dot(ln, h));
                    float extU = Mathf.Abs(Vector3.Dot(lu, h));
                    float extV = Mathf.Abs(Vector3.Dot(lv, h));

                    Vector3 wn = rot * ln;
                    Vector3 wu = rot * (lu * extU);
                    Vector3 wv = rot * (lv * extV);
                    Vector3 fc = center + wn * extN;

                    Vector3 p0 = fc - wu - wv;
                    Vector3 p1 = fc + wu - wv;
                    Vector3 p2 = fc + wu + wv;
                    Vector3 p3 = fc - wu + wv;

                    float uvW = extU * 2f;
                    float uvH = extV * 2f;
                    AddQuad(sub, p0, p1, p2, p3, wn, wn, wn, wn,
                        new Vector2(0f, 0f), new Vector2(uvW, 0f), new Vector2(uvW, uvH), new Vector2(0f, uvH));
                }
            }

            /// <summary>Box with a crisp upper-edge chamfer bevel so aerospace housings never read as raw cubes.</summary>
            public void AddChamferedBox(int sub, Vector3 center, Vector3 size, float bevel)
            {
                float b = Mathf.Min(bevel, Mathf.Min(size.x, Mathf.Min(size.y, size.z)) * 0.25f);
                if (b <= 0.002f)
                {
                    AddBox(sub, center, size);
                    return;
                }
                // Lower main body + inset top cap + 4 angled bevel skirts.
                float bodyH = size.y - b;
                AddBox(sub, new Vector3(center.x, center.y - b * 0.5f, center.z), new Vector3(size.x, bodyH, size.z));
                float y0 = center.y + size.y * 0.5f - b;
                float y1 = center.y + size.y * 0.5f;
                float hx0 = size.x * 0.5f, hz0 = size.z * 0.5f;
                float hx1 = hx0 - b, hz1 = hz0 - b;

                // Top flat cap.
                Vector3 t0 = new Vector3(center.x - hx1, y1, center.z - hz1);
                Vector3 t1 = new Vector3(center.x + hx1, y1, center.z - hz1);
                Vector3 t2 = new Vector3(center.x + hx1, y1, center.z + hz1);
                Vector3 t3 = new Vector3(center.x - hx1, y1, center.z + hz1);
                AddQuad(sub, t0, t1, t2, t3, Vector3.up, Vector3.up, Vector3.up, Vector3.up,
                    new Vector2(0f, 0f), new Vector2(hx1 * 2f, 0f), new Vector2(hx1 * 2f, hz1 * 2f), new Vector2(0f, hz1 * 2f));

                // 4 chamfered upper bevel quads.
                Vector3 b0 = new Vector3(center.x - hx0, y0, center.z - hz0);
                Vector3 b1 = new Vector3(center.x + hx0, y0, center.z - hz0);
                Vector3 b2 = new Vector3(center.x + hx0, y0, center.z + hz0);
                Vector3 b3 = new Vector3(center.x - hx0, y0, center.z + hz0);

                AddBevelQuad(sub, b0, b1, t1, t0, new Vector3(0f, 1f, -1f).normalized);
                AddBevelQuad(sub, b1, b2, t2, t1, new Vector3(1f, 1f, 0f).normalized);
                AddBevelQuad(sub, b2, b3, t3, t2, new Vector3(0f, 1f, 1f).normalized);
                AddBevelQuad(sub, b3, b0, t0, t3, new Vector3(-1f, 1f, 0f).normalized);
            }

            void AddBevelQuad(int sub, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n)
            {
                AddQuad(sub, p0, p1, p2, p3, n, n, n, n,
                    new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0.2f), new Vector2(0f, 0.2f));
            }

            public void AddBeam(int sub, Vector3 a, Vector3 b, float thickness)
            {
                Vector3 dir = b - a;
                float len = dir.magnitude;
                if (len < 0.001f) return;
                Quaternion rot = Quaternion.LookRotation(dir / len);
                AddOrientedBox(sub, (a + b) * 0.5f, rot, new Vector3(thickness, thickness, len));
            }

            public void AddCylinderBetween(int sub, Vector3 a, Vector3 b, float radius, int segs)
            {
                Vector3 dir = b - a;
                float len = dir.magnitude;
                if (len < 0.001f) return;
                AddCylinder(sub, (a + b) * 0.5f, radius, radius, len, segs, dir / len);
            }

            public void AddPipePath(int sub, Vector3[] pts, float radius, int segs)
            {
                if (pts == null || pts.Length < 2) return;
                for (int i = 0; i < pts.Length - 1; i++)
                {
                    AddCylinderBetween(sub, pts[i], pts[i + 1], radius, segs);
                    if (i > 0)
                        AddSphere(sub, pts[i], radius * 1.08f, segs, 6);
                }
            }

            public void AddCylinder(int sub, Vector3 center, float rBot, float rTop, float height, int segs,
                                    Vector3 axis, bool capBot = true, bool capTop = true)
            {
                Vector3 up = axis.normalized;
                Vector3 refV = Mathf.Abs(up.y) > 0.9f ? Vector3.right : Vector3.up;
                Vector3 right = Vector3.Cross(up, refV).normalized;
                Vector3 fwd = Vector3.Cross(right, up).normalized;
                float halfH = height * 0.5f;
                Vector3 cBot = center - up * halfH;
                Vector3 cTop = center + up * halfH;
                float slope = (rBot - rTop) / Mathf.Max(0.001f, height);

                for (int i = 0; i < segs; i++)
                {
                    float a0 = (i / (float)segs) * Mathf.PI * 2f;
                    float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
                    Vector3 d0 = right * Mathf.Cos(a0) + fwd * Mathf.Sin(a0);
                    Vector3 d1 = right * Mathf.Cos(a1) + fwd * Mathf.Sin(a1);

                    Vector3 n0 = (d0 + up * slope).normalized;
                    Vector3 n1 = (d1 + up * slope).normalized;

                    Vector3 p0 = cBot + d0 * rBot;
                    Vector3 p1 = cBot + d1 * rBot;
                    Vector3 p2 = cTop + d1 * rTop;
                    Vector3 p3 = cTop + d0 * rTop;

                    float u0 = i / (float)segs;
                    float u1 = (i + 1) / (float)segs;
                    AddQuad(sub, p0, p1, p2, p3, n0, n1, n1, n0,
                        new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, height), new Vector2(u0, height));

                    if (capTop && rTop > 0.0005f)
                    {
                        int ci = verts.Count;
                        verts.Add(cTop); normals.Add(up); uvs.Add(new Vector2(0.5f, 0.5f));
                        verts.Add(p3); normals.Add(up); uvs.Add(new Vector2(0.5f + Mathf.Cos(a0) * 0.5f, 0.5f + Mathf.Sin(a0) * 0.5f));
                        verts.Add(p2); normals.Add(up); uvs.Add(new Vector2(0.5f + Mathf.Cos(a1) * 0.5f, 0.5f + Mathf.Sin(a1) * 0.5f));
                        AddTri(sub, ci, ci + 1, ci + 2, up);
                    }
                    if (capBot && rBot > 0.0005f)
                    {
                        int ci = verts.Count;
                        verts.Add(cBot); normals.Add(-up); uvs.Add(new Vector2(0.5f, 0.5f));
                        verts.Add(p0); normals.Add(-up); uvs.Add(new Vector2(0.5f + Mathf.Cos(a0) * 0.5f, 0.5f + Mathf.Sin(a0) * 0.5f));
                        verts.Add(p1); normals.Add(-up); uvs.Add(new Vector2(0.5f + Mathf.Cos(a1) * 0.5f, 0.5f + Mathf.Sin(a1) * 0.5f));
                        AddTri(sub, ci, ci + 1, ci + 2, -up);
                    }
                }
            }

            public void AddDomedTank(int sub, Vector3 center, float radius, float straightLen, Vector3 axis, int segs, int domeRings)
            {
                Vector3 up = axis.normalized;
                Vector3 refV = Mathf.Abs(up.y) > 0.9f ? Vector3.right : Vector3.up;
                Vector3 right = Vector3.Cross(up, refV).normalized;
                Vector3 fwd = Vector3.Cross(right, up).normalized;
                float halfL = straightLen * 0.5f;

                // Straight cylindrical barrel.
                AddCylinder(sub, center, radius, radius, straightLen, segs, up, false, false);

                // Two smooth hemispherical end-cap domes (lathed).
                for (int end = -1; end <= 1; end += 2)
                {
                    Vector3 domeOrigin = center + up * (end * halfL);
                    for (int r = 0; r < domeRings; r++)
                    {
                        float phi0 = (r / (float)domeRings) * (Mathf.PI * 0.5f);
                        float phi1 = ((r + 1) / (float)domeRings) * (Mathf.PI * 0.5f);
                        float rad0 = Mathf.Cos(phi0) * radius;
                        float rad1 = Mathf.Cos(phi1) * radius;
                        float y0 = Mathf.Sin(phi0) * radius * end;
                        float y1 = Mathf.Sin(phi1) * radius * end;

                        for (int i = 0; i < segs; i++)
                        {
                            float a0 = (i / (float)segs) * Mathf.PI * 2f;
                            float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
                            Vector3 d0 = right * Mathf.Cos(a0) + fwd * Mathf.Sin(a0);
                            Vector3 d1 = right * Mathf.Cos(a1) + fwd * Mathf.Sin(a1);

                            Vector3 p0 = domeOrigin + d0 * rad0 + up * y0;
                            Vector3 p1 = domeOrigin + d1 * rad0 + up * y0;
                            Vector3 p2 = domeOrigin + d1 * rad1 + up * y1;
                            Vector3 p3 = domeOrigin + d0 * rad1 + up * y1;

                            Vector3 n0 = (p0 - domeOrigin).normalized;
                            Vector3 n1 = (p1 - domeOrigin).normalized;
                            Vector3 n2 = (p2 - domeOrigin).normalized;
                            Vector3 n3 = (p3 - domeOrigin).normalized;

                            float u0 = i / (float)segs;
                            float u1 = (i + 1) / (float)segs;
                            float v0 = r / (float)domeRings;
                            float v1 = (r + 1) / (float)domeRings;

                            if (r == domeRings - 1)
                            {
                                int ci = verts.Count;
                                Vector3 pole = domeOrigin + up * (end * radius);
                                Vector3 pn = up * end;
                                verts.Add(p0); normals.Add(n0); uvs.Add(new Vector2(u0, v0));
                                verts.Add(p1); normals.Add(n1); uvs.Add(new Vector2(u1, v0));
                                verts.Add(pole); normals.Add(pn); uvs.Add(new Vector2((u0 + u1) * 0.5f, 1f));
                                AddTri(sub, ci, ci + 1, ci + 2, (n0 + n1 + pn).normalized);
                            }
                            else
                            {
                                AddQuad(sub, p0, p1, p2, p3, n0, n1, n2, n3,
                                    new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1));
                            }
                        }
                    }
                }
            }

            public void AddSphere(int sub, Vector3 center, float radius, int segs, int rings)
            {
                for (int r = 0; r < rings; r++)
                {
                    float phi0 = -Mathf.PI * 0.5f + (r / (float)rings) * Mathf.PI;
                    float phi1 = -Mathf.PI * 0.5f + ((r + 1) / (float)rings) * Mathf.PI;
                    float rad0 = Mathf.Cos(phi0) * radius;
                    float rad1 = Mathf.Cos(phi1) * radius;
                    float y0 = Mathf.Sin(phi0) * radius;
                    float y1 = Mathf.Sin(phi1) * radius;

                    for (int i = 0; i < segs; i++)
                    {
                        float a0 = (i / (float)segs) * Mathf.PI * 2f;
                        float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
                        Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                        Vector3 d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));

                        Vector3 p0 = center + d0 * rad0 + Vector3.up * y0;
                        Vector3 p1 = center + d1 * rad0 + Vector3.up * y0;
                        Vector3 p2 = center + d1 * rad1 + Vector3.up * y1;
                        Vector3 p3 = center + d0 * rad1 + Vector3.up * y1;

                        Vector3 n0 = (p0 - center).normalized;
                        Vector3 n1 = (p1 - center).normalized;
                        Vector3 n2 = (p2 - center).normalized;
                        Vector3 n3 = (p3 - center).normalized;

                        AddQuad(sub, p0, p1, p2, p3, n0, n1, n2, n3,
                            new Vector2(i / (float)segs, r / (float)rings),
                            new Vector2((i + 1) / (float)segs, r / (float)rings),
                            new Vector2((i + 1) / (float)segs, (r + 1) / (float)rings),
                            new Vector2(i / (float)segs, (r + 1) / (float)rings));
                    }
                }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                if (verts.Count > 65000)
                    mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(verts);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.subMeshCount = subTris.Length;
                for (int i = 0; i < subTris.Length; i++)
                    mesh.SetTriangles(subTris[i], i);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}

