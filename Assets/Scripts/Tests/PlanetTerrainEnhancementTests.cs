using GameDevTV.RTS.Environment;
using NUnit.Framework;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    public class PlanetTerrainEnhancementTests
    {
        [Test]
        public void EnhanceMarsHeight01_PullsRidgesAwayFromNeighbors()
        {
            var hm = new Texture2D(8, 8, TextureFormat.RGBA32, false);
            hm.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
                hm.SetPixel(x, y, new Color(0.5f, 0f, 0f, 1f));
            hm.SetPixel(4, 4, Color.white);
            hm.Apply(false, false);

            float u = 4.5f / 7f;
            float v = 4.5f / 7f;
            float raw = PlanetTerrainBuilder.SampleHeightmap01(hm, u, v);
            float enhanced = PlanetTerrainBuilder.EnhanceMarsHeight01(raw, u, v, hm);
            Assert.Greater(enhanced, raw + 0.02f);
            Object.DestroyImmediate(hm);
        }

        [Test]
        public void SampleWorldY_StillFlattensLandingAfterEnhancement()
        {
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            for (int i = 0; i < 16; i++) t.SetPixel(i % 4, i / 4, Color.white);
            t.Apply(false, false);
            var cfg = ScriptableObject.CreateInstance<PlanetConfig>();
            cfg.MapWidth = 8;
            cfg.MapHeight = 8;
            cfg.Heightmap = t;
            cfg.HeightAmplitude = 20f;
            cfg.LandingFlatRadius = 6f;
            var landing = new Vector3(4f, 0f, 4f);
            var p = PlanetTerrainBuilder.MakeParams(cfg, 1f, landing);
            float y = PlanetTerrainBuilder.SampleWorldY(landing.x, landing.z, in p);
            Assert.That(y, Is.EqualTo(0f).Within(0.1f));
            Object.DestroyImmediate(t);
            Object.DestroyImmediate(cfg);
        }
    }
}