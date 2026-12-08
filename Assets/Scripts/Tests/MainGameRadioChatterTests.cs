using GameDevTV.RTS.MainGame;
using NUnit.Framework;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK item 34 radio chatter: throttle, dedup, and warning priority (APPROVED Brian t108u, t112u).</summary>
    public class MainGameRadioChatterTests
    {
        [SetUp]
        public void SetUp()
        {
            MainGameRadioChatter.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            MainGameRadioChatter.ResetForTests();
        }

        [Test]
        public void DropsDuplicateKeysWithinTenSeconds()
        {
            float t = 0f;
            MainGameRadioChatter.Now = () => t;
            MainGameRadioChatter.Push(MainGameRadioChatter.Priority.Info, "ice-found", "Ava Reyes", "Surveyor", "Ice confirmed!");
            MainGameRadioChatter.Push(MainGameRadioChatter.Priority.Info, "ice-found", "Ava Reyes", "Surveyor", "Ice confirmed again.");
            Assert.AreEqual(1, MainGameRadioChatter.QueueCount);
            Assert.IsNotNull(MainGameRadioChatter.Tick(), "show the first line so the key leaves the queue");
            t = 11f;
            MainGameRadioChatter.Push(MainGameRadioChatter.Priority.Info, "ice-found", "Ava Reyes", "Surveyor", "Ice confirmed later.");
            Assert.AreEqual(1, MainGameRadioChatter.QueueCount, "after 10s a shown line may be queued again");
        }

        [Test]
        public void WarningsJumpAheadOfInfo()
        {
            float t = 0f;
            MainGameRadioChatter.Now = () => t;
            MainGameRadioChatter.Push(MainGameRadioChatter.Priority.Info, "cable-out", "Tomas Okafor", "Builder", "Heading out.");
            MainGameRadioChatter.Push(MainGameRadioChatter.Priority.Warning, "low-air", "Kenji Sato", "Engineer", "Air reserves low!");
            var first = MainGameRadioChatter.Tick();
            Assert.IsNotNull(first);
            Assert.AreEqual("low-air", first.Key);
            t = 2f;
            var second = MainGameRadioChatter.Tick();
            Assert.IsNotNull(second);
            Assert.AreEqual("cable-out", second.Key);
        }

        [Test]
        public void ThrottleIsTwoSecondsOfRealTime()
        {
            float t = 0f;
            MainGameRadioChatter.Now = () => t;
            MainGameRadioChatter.Push(MainGameRadioChatter.Priority.Info, "a", "CAPCOM", "Command", "One.");
            MainGameRadioChatter.Push(MainGameRadioChatter.Priority.Info, "b", "CAPCOM", "Command", "Two.");
            Assert.IsNotNull(MainGameRadioChatter.Tick());
            Assert.IsNull(MainGameRadioChatter.Tick(), "second line waits");
            t = 1.9f;
            Assert.IsNull(MainGameRadioChatter.Tick());
            t = 2.0f;
            var next = MainGameRadioChatter.Tick();
            Assert.IsNotNull(next);
            Assert.AreEqual("b", next.Key);
        }

        [Test]
        public void LineUsesNameAndRole()
        {
            float t = 0f;
            MainGameRadioChatter.Now = () => t;
            MainGameRadioChatter.Push(MainGameRadioChatter.Priority.Info, "k", "Tomas Okafor", "Builder", "Copy that.");
            var line = MainGameRadioChatter.Tick();
            Assert.AreEqual("[Tomas Okafor, Builder]: Copy that.", line.Display);
            Assert.AreEqual("k_0", line.VoiceId, "Push without a voice id uses the key");
        }

        [Test]
        public void VoiceSlotsAndIds_AreStable()
        {
            Assert.AreEqual("lessac", MainGameRadioChatter.VoiceSlotFor("Mara Voss"));
            Assert.AreEqual("ryan", MainGameRadioChatter.VoiceSlotFor("Kenji Sato"));
            Assert.AreEqual("amy", MainGameRadioChatter.VoiceSlotFor("Ava Reyes"));
            Assert.AreEqual("alan", MainGameRadioChatter.VoiceSlotFor("CAPCOM"));
            Assert.AreEqual("alan", MainGameRadioChatter.VoiceSlotFor(null));
            Assert.AreEqual("build-crew", MainGameRadioChatter.BaseVoiceKey("build-crew-Ice Aquifer"));
            Assert.AreEqual("survey-depart", MainGameRadioChatter.BaseVoiceKey("survey-depart"));
            Assert.AreEqual("Audio/Comms/ice-found_0__lessac",
                MainGameRadioChatter.ClipResourcePath("ice-found_0", "lessac"));
        }
    }
}
