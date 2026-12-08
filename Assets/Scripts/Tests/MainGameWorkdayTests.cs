using GameDevTV.RTS.MainGame;
using NUnit.Framework;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK item 37 (t122u): real 24 h clock; work 08:00-12:00 and 13:00-17:00.</summary>
    public class MainGameWorkdayTests
    {
        [Test]
        public void ClockIsRealTime()
        {
            Assert.AreEqual(3600f, MainGameWorkday.SecondsPerWorkHour, 1e-4f, "1x: a work hour is a real hour");
            Assert.AreEqual(604800f, MainGameTimeLapse.SecondsPerWeekNormal, 1e-2f, "a week is 7 x 24 h");
            Assert.AreEqual(1f, MainGameTimeLapse.MultiplierFor(MainGameTimeLapse.Speed.Normal));
            Assert.AreEqual(10f, MainGameTimeLapse.MultiplierFor(MainGameTimeLapse.Speed.Fast));
            Assert.AreEqual(100f, MainGameTimeLapse.MultiplierFor(MainGameTimeLapse.Speed.Faster));
            Assert.AreEqual(1000f, MainGameTimeLapse.MultiplierFor(MainGameTimeLapse.Speed.Fastest));
        }

        [Test]
        public void HudShowsDayClockAndBlock()
        {
            Assert.AreEqual("Week 3 · Day 2/7 · 13:54 · Work block 2", MainGameWorkday.HudText(3, 1, 13.9f));
            Assert.AreEqual("Week 0 · Day 1/7 · 08:00 · Work block 1", MainGameWorkday.HudText(0, 0, 8f));
            Assert.AreEqual("Week 0 · Day 1/7 · 12:30 · Break", MainGameWorkday.HudText(0, 0, 12.5f));
            Assert.AreEqual("Week 0 · Day 1/7 · 18:00 · Evening", MainGameWorkday.HudText(0, 0, 18f));
            Assert.AreEqual("Week 0 · Day 7/7 · 02:15 · Night", MainGameWorkday.HudText(0, 6, 2.25f));
            Assert.IsTrue(MainGameWorkday.IsWorkHour(9f));
            Assert.IsFalse(MainGameWorkday.IsWorkHour(12.5f));
            Assert.IsTrue(MainGameWorkday.IsWorkHour(16.9f));
            Assert.IsFalse(MainGameWorkday.IsWorkHour(17f));
            Assert.IsFalse(MainGameWorkday.IsWorkHour(7.9f));
        }

        [Test]
        public void BuildTimesReadInWorkdays()
        {
            Assert.AreEqual("14 workdays", MainGameColonyTime.FormatBuildWeeks(2));
            Assert.AreEqual("7 workdays", MainGameColonyTime.FormatBuildWeeks(1));
            Assert.AreEqual("13 workdays 4 h", MainGameWorkday.WorkLeftText(108f));
            Assert.AreEqual("6 h", MainGameWorkday.WorkLeftText(6f));
            Assert.AreEqual("1 workday", MainGameWorkday.WorkLeftText(8f));
            Assert.AreEqual("10 workdays 4 h of work left", MainGameColonyTime.FormatSiteProgress(0, 2, 0.5f, true));
        }
    }
}
