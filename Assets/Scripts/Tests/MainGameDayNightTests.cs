using GameDevTV.RTS.MainGame;
using NUnit.Framework;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>Day/night curves and camp-lamp bookkeeping for the real-time clock.</summary>
    public class MainGameDayNightTests
    {
        [Test]
        public void NoonIsBrighterThanDuskAndMidnight()
        {
            MainGameDayNight.Evaluate(12f, out float noon, out _, out float elevNoon, out _);
            MainGameDayNight.Evaluate(18f, out float dusk, out float duskWarm, out float elevDusk, out _);
            MainGameDayNight.Evaluate(0f, out float midnight, out _, out float elevMid, out _);

            Assert.Greater(noon, dusk, "noon brighter than sunset");
            Assert.Greater(dusk, midnight, "sunset brighter than midnight");
            Assert.Greater(noon, 0.95f);
            Assert.Less(midnight, 0.35f);
            Assert.Greater(midnight, 0.15f);
            Assert.Greater(elevNoon, 60f);
            Assert.Less(elevNoon, 80f, "noon sun stays below zenith so buildings keep a shadow");
            Assert.Less(elevMid, -80f);
            Assert.Less(Mathf.Abs(elevDusk), 8f);
            Assert.Greater(duskWarm, 0.5f, "sunset should warm the horizon");
        }

        [Test]
        public void SunRisesEastAndSetsWest()
        {
            MainGameDayNight.Evaluate(6f, out _, out _, out float e6, out float y6);
            MainGameDayNight.Evaluate(18f, out _, out _, out float e18, out float y18);
            MainGameDayNight.Evaluate(9f, out _, out _, out float e9, out float y9);
            Vector3 rise = MainGameDayNight.SunDirection(e6, y6);
            Vector3 set = MainGameDayNight.SunDirection(e18, y18);
            Assert.Greater(rise.x, 0.9f, "sunrise in the east (+x)");
            Assert.Less(set.x, -0.9f, "sunset in the west (-x)");
            Assert.Greater(MainGameDayNight.SunDirection(e9, y9).y, 0.4f, "mid-morning sun is up");
            Assert.Greater(MainGameDayNight.SunVisibility(30f), 0.99f);
            Assert.Less(MainGameDayNight.SunVisibility(-10f), 0.01f);
        }

        [Test]
        public void SunriseAlsoWarms()
        {
            MainGameDayNight.Evaluate(6f, out _, out float dawnWarm, out float elev, out _);
            Assert.Less(Mathf.Abs(elev), 8f);
            Assert.Greater(dawnWarm, 0.5f);
        }

        [Test]
        public void PadLampRegistersAndClears()
        {
            MainGameCampLights.Clear();
            Assert.AreEqual(0, MainGameCampLights.PadLampCount);
            MainGameCampLights.EnsurePadLight(7, new Vector3(10f, 0f, 10f));
            Assert.IsTrue(MainGameCampLights.HasPadLamp(7));
            Assert.AreEqual(1, MainGameCampLights.PadLampCount);
            MainGameCampLights.EnsurePadLight(7, new Vector3(10f, 0f, 10f));
            Assert.AreEqual(1, MainGameCampLights.PadLampCount, "second ensure is a no-op");
            MainGameCampLights.RemovePadLight(7);
            Assert.IsFalse(MainGameCampLights.HasPadLamp(7));
            Assert.AreEqual(0, MainGameCampLights.PadLampCount);
            MainGameCampLights.Clear();
        }

        [Test]
        public void NightBrightnessScalesLamps()
        {
            MainGameCampLights.Clear();
            MainGameCampLights.EnsurePadLight(3, Vector3.zero);
            var root = GameObject.Find("MainGameCampLights");
            Assert.IsNotNull(root);
            var light = root.GetComponentInChildren<Light>();
            Assert.IsNotNull(light);
            MainGameCampLights.SetNightBrightness(0f);
            Assert.Less(light.intensity, 0.05f);
            MainGameCampLights.SetNightBrightness(1f);
            Assert.Greater(light.intensity, 1f);
            MainGameCampLights.Clear();
        }
    }
}
