using UnityEngine;

namespace GameDevTV.RTS.UI
{
    /// <summary>Procedural art for the main menu (no image assets): starfield, Mars-like planet, slanted button shapes.</summary>
    public static class MainMenuArt
    {
        public static readonly Color Navy = new Color32(0x0B, 0x1E, 0x3F, 255);
        public static readonly Color Card = new Color32(0x12, 0x2A, 0x57, 255);
        public static readonly Color DeepNavy = new Color32(0x06, 0x10, 0x26, 255);
        public static readonly Color Orange = new Color32(0xFF, 0x6B, 0x1A, 255);
        public static readonly Color Yellow = new Color32(0xFF, 0xD2, 0x3F, 255);
        public static readonly Color Cyan = new Color32(0x00, 0xC2, 0xFF, 255);
        public static readonly Color Red = new Color32(0xE6, 0x39, 0x46, 255);
        public static readonly Color White = new Color32(0xF5, 0xF5, 0xF5, 255);

        static Texture2D NewTex(int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            return t;
        }

        public static Texture2D Starfield(int w = 1600, int h = 900)
        {
            var t = NewTex(w, h);
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = y / (float)(h - 1); // 0 bottom
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)(w - 1);
                    Color c = Color.Lerp(DeepNavy, Navy, Mathf.SmoothStep(0f, 1f, v * 0.9f + 0.1f * u));
                    // warm glow behind the planet (bottom right)
                    float gx = u - 0.82f, gy = (v - 0.18f) * 1.4f;
                    float glow = Mathf.Exp(-(gx * gx + gy * gy) * 7f);
                    c = Color.Lerp(c, new Color32(0x6B, 0x2A, 0x1A, 255), glow * 0.55f);
                    px[y * w + x] = c;
                }
            }
            var rnd = new System.Random(20261202);
            for (int i = 0; i < 620; i++)
            {
                int x = rnd.Next(2, w - 2), y = rnd.Next(2, h - 2);
                float b = 0.25f + (float)rnd.NextDouble() * 0.75f;
                Color star = Color.Lerp(White, rnd.Next(5) == 0 ? Cyan : Yellow, 0.35f) * b;
                star.a = 1f;
                px[y * w + x] = Color.Lerp(px[y * w + x], star, 0.9f);
                if (b > 0.85f)
                {
                    foreach (var d in new[] { new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1) })
                        px[(y + d.y) * w + x + d.x] = Color.Lerp(px[(y + d.y) * w + x + d.x], star, 0.45f);
                }
            }
            t.SetPixels(px);
            t.Apply(false, false);
            return t;
        }

        /// <summary>GLSL-style smoothstep between two edges (Mathf.SmoothStep takes a 0-1 amount instead).</summary>
        static float Edge(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        static float Fbm(float x, float y)
        {
            float a = 0.5f, f = 1f, s = 0f;
            for (int o = 0; o < 5; o++) { s += a * Mathf.PerlinNoise(x * f + 31.7f, y * f + 11.3f); f *= 2.1f; a *= 0.5f; }
            return s;
        }

        public static Sprite Planet(int size = 640)
        {
            var t = NewTex(size, size);
            PaintPlanet(t, new Color[size * size], size);
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>
        /// Cached per-pixel geometry of the menu planet disc, so each spin frame only has to look up the surface.
        /// </summary>
        public sealed class PlanetSpinner
        {
            const float R = 0.84f;
            readonly int size, mw = 1024, mh = 512;
            readonly Color[] map;
            readonly float[] lit, rimLit, alpha, lon0, vv;
            readonly bool[] inside;
            readonly Color shade = new Color32(0x0A, 0x14, 0x30, 255);

            public PlanetSpinner(int size = 640)
            {
                this.size = size;
                map = BuildSurfaceMap(mw, mh);
                int n = size * size;
                lit = new float[n]; rimLit = new float[n]; alpha = new float[n]; lon0 = new float[n]; vv = new float[n];
                inside = new bool[n];
                Vector3 light = new Vector3(-0.55f, 0.5f, 0.67f).normalized;
                float half = size * 0.5f;
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int i = y * size + x;
                    float nx = (x - half) / half, ny = (y - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny) / R;
                    if (r <= 1.0f)
                    {
                        inside[i] = true;
                        float px0 = nx / R, py0 = ny / R;
                        float z = Mathf.Sqrt(Mathf.Max(0f, 1f - px0 * px0 - py0 * py0));
                        float diff = Mathf.Max(0f, Vector3.Dot(new Vector3(px0, py0, z), light));
                        float l = Mathf.Pow(diff, 0.85f);
                        lit[i] = 0.06f + 0.9f * l;
                        rimLit[i] = Mathf.Clamp01(Mathf.Pow(1f - z, 3f) * (0.35f + 0.9f * l) * 0.5f);
                        alpha[i] = Mathf.Clamp01((1f - r) * R * half * 0.9f);
                        lon0[i] = Mathf.Atan2(px0, z) / (2f * Mathf.PI);
                        vv[i] = Mathf.Asin(Mathf.Clamp(py0, -1f, 1f)) / Mathf.PI + 0.5f;
                    }
                    else
                    {
                        alpha[i] = Mathf.Exp(-(r - 1f) * 16f) * 0.42f;
                    }
                }
            }

            /// <summary>Paints the planet turned by <paramref name="spinDegrees"/> around its vertical (polar) axis.</summary>
            public void Paint(Texture2D t, Color[] px, float spinDegrees)
            {
                float turn = spinDegrees / 360f;
                for (int i = 0; i < px.Length; i++)
                {
                    Color c;
                    if (inside[i])
                    {
                        Color albedo = Sample(lon0[i] + 0.5f + turn, vv[i]);
                        c = Color.Lerp(shade, albedo, lit[i]);
                        c = Color.Lerp(c, Cyan, rimLit[i]);
                        c.a = alpha[i];
                    }
                    else
                    {
                        c = new Color(Cyan.r, Cyan.g, Cyan.b, alpha[i]);
                    }
                    px[i] = c;
                }
                t.SetPixels(px);
                t.Apply(false, false);
            }

            // Bilinear sample; u wraps around the longitude, v clamps at the poles.
            Color Sample(float u, float v)
            {
                float fx = u * mw - 0.5f, fy = Mathf.Clamp01(v) * mh - 0.5f;
                int x0 = Mathf.FloorToInt(fx), y0 = Mathf.Clamp(Mathf.FloorToInt(fy), 0, mh - 1);
                float tx = fx - x0, ty = Mathf.Clamp01(fy - y0);
                int y1 = Mathf.Min(y0 + 1, mh - 1);
                int xa = ((x0 % mw) + mw) % mw, xb = (((x0 + 1) % mw) + mw) % mw;
                Color a = Color.LerpUnclamped(map[y0 * mw + xa], map[y0 * mw + xb], tx);
                Color b = Color.LerpUnclamped(map[y1 * mw + xa], map[y1 * mw + xb], tx);
                return Color.LerpUnclamped(a, b, ty);
            }
        }

        /// <summary>
        /// Surface map of the menu planet: u runs around the longitude (wraps), v from the south pole to the north pole.
        /// Lighting-independent albedo including the polar cap.
        /// </summary>
        static Color[] BuildSurfaceMap(int w, int h)
        {
            var px = new Color[w * h];
            Color rust = new Color32(0x5A, 0x16, 0x08, 255), mid = new Color32(0xC2, 0x3E, 0x12, 255), dust = new Color32(0xE8, 0x7A, 0x34, 255);
            for (int y = 0; y < h; y++)
            {
                float lat = ((y + 0.5f) / h - 0.5f) * Mathf.PI;
                float py0 = Mathf.Sin(lat), cl = Mathf.Cos(lat);
                for (int x = 0; x < w; x++)
                {
                    float lon = ((x + 0.5f) / w - 0.5f) * 2f * Mathf.PI;
                    float sx = cl * Mathf.Sin(lon), sz = cl * Mathf.Cos(lon);
                    float n = Fbm3(sx * 1.7f + 4f, py0 * 1.7f, sz * 1.7f);
                    float bands = Fbm3(sx * 0.8f, py0 * 4.5f, sz * 0.8f);
                    float t01 = Mathf.Clamp01((n * 0.7f + bands * 0.5f - 0.15f - 0.5f) * 2.4f + 0.5f);
                    Color albedo = t01 < 0.5f ? Color.Lerp(rust, mid, t01 * 2f) : Color.Lerp(mid, dust, (t01 - 0.5f) * 2f);
                    float cap = Edge(0.8f, 0.92f, py0 + (n - 0.5f) * 0.18f);
                    albedo = Color.Lerp(albedo, new Color32(0xE4, 0xEA, 0xF2, 255), cap * 0.8f);
                    albedo.a = 1f;
                    px[y * w + x] = albedo;
                }
            }
            return px;
        }

        static void PaintPlanet(Texture2D t, Color[] px, int size)
        {
            Vector3 light = new Vector3(-0.55f, 0.5f, 0.67f).normalized;
            const float R = 0.84f;
            Color rust = new Color32(0x5A, 0x16, 0x08, 255), mid = new Color32(0xC2, 0x3E, 0x12, 255), dust = new Color32(0xE8, 0x7A, 0x34, 255);
            Color shade = new Color32(0x0A, 0x14, 0x30, 255);
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float nx = (x - half) / half, ny = (y - half) / half;
                float r = Mathf.Sqrt(nx * nx + ny * ny) / R;
                Color c = Color.clear;
                if (r <= 1.0f)
                {
                    float px0 = nx / R, py0 = ny / R;
                    float z = Mathf.Sqrt(Mathf.Max(0f, 1f - px0 * px0 - py0 * py0));
                    float n = Fbm3(px0 * 1.7f + 4f, py0 * 1.7f, z * 1.7f);
                    float bands = Fbm3(px0 * 0.8f, py0 * 4.5f, z * 0.8f);
                    float t01 = Mathf.Clamp01((n * 0.7f + bands * 0.5f - 0.15f - 0.5f) * 2.4f + 0.5f);
                    Color albedo = t01 < 0.5f ? Color.Lerp(rust, mid, t01 * 2f) : Color.Lerp(mid, dust, (t01 - 0.5f) * 2f);
                    // polar cap
                    float cap = Edge(0.8f, 0.92f, py0 + (n - 0.5f) * 0.18f);
                    albedo = Color.Lerp(albedo, new Color32(0xE4, 0xEA, 0xF2, 255), cap * 0.8f);
                    float diff = Mathf.Max(0f, Vector3.Dot(new Vector3(px0, py0, z), light));
                    float lit = Mathf.Pow(diff, 0.85f);
                    c = Color.Lerp(shade, albedo, 0.06f + 0.9f * lit);
                    // thin atmosphere on the limb, strongest on the lit side
                    float rim = Mathf.Pow(1f - z, 3f) * (0.35f + 0.9f * lit);
                    c = Color.Lerp(c, Cyan, Mathf.Clamp01(rim * 0.5f));
                    // antialias edge
                    c.a = Mathf.Clamp01((1f - r) * R * half * 0.9f);
                }
                else
                {
                    float halo = Mathf.Exp(-(r - 1f) * 16f) * 0.42f;
                    c = new Color(Cyan.r, Cyan.g, Cyan.b, halo);
                }
                px[y * size + x] = c;
            }
            t.SetPixels(px);
            t.Apply(false, false);
        }

        /// <summary>3D noise: blends the 2D fractal noise over the XY, ZY and XZ planes so the surface wraps around the sphere.</summary>
        static float Fbm3(float x, float y, float z)
        {
            float ax = Mathf.Abs(x), ay = Mathf.Abs(y), az = Mathf.Abs(z);
            float sum = ax + ay + az + 1e-4f;
            float wx = ax / sum, wy = ay / sum, wz = az / sum;
            return wx * Fbm(z + 17.3f, y + 5.1f) + wy * Fbm(x, z + 23.7f) + wz * Fbm(x, y);
        }

        /// <summary>Left-to-right fade (opaque on the left) used as a scrim behind the menu text.</summary>
        public static Sprite SideScrim(Color color)
        {
            const int w = 256;
            var t = NewTex(w, 4);
            for (int x = 0; x < w; x++)
            {
                float a = Mathf.Pow(1f - x / (float)(w - 1), 1.6f) * color.a;
                for (int y = 0; y < 4; y++) t.SetPixel(x, y, new Color(color.r, color.g, color.b, a));
            }
            t.Apply(false, false);
            return Sprite.Create(t, new Rect(0, 0, w, 4), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>A slanted (parallelogram) button shape; <paramref name="outline"/> makes a hollow border version.</summary>
        public static Sprite Slanted(int w, int h, int slant, int outline)
        {
            var t = NewTex(w, h);
            for (int y = 0; y < h; y++)
            {
                float k = y / (float)(h - 1);
                float xl = slant * k, xr = w - slant + slant * k;
                for (int x = 0; x < w; x++)
                {
                    float inside = Mathf.Clamp01(Mathf.Min(x - xl + 0.5f, xr - x + 0.5f));
                    float a = inside;
                    if (outline > 0)
                    {
                        float vertEdge = Mathf.Min(y + 0.5f, h - y - 0.5f);
                        float edge = Mathf.Min(Mathf.Min(x - xl, xr - x), vertEdge);
                        float ring = Mathf.Clamp01(outline - edge + 0.5f);
                        a = inside * ring;
                    }
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            t.Apply(false, false);
            return Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
