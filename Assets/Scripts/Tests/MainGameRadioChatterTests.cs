using GameDevTV.RTS.MainGame;
using NUnit.Framework;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK item 34 radio chatter: throttle, dedup, and warning priority (APPROVED Brian t108u, t112u).</summary>
    public class MainGameRadioChatterTests
    {
        [SetUp]
        public void SetUp()
        {
            MainGameRadioChatter.ResetForTests();
            MainGameColonistVoice.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            MainGameRadioChatter.ResetForTests();
            MainGameColonistVoice.ResetForTests();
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

        // ── t295u: colonist voice nags (processor unpowered, low air, low food) ─────────────────────

        static MainGameColony VoiceColony()
        {
            var c = MainGameColony.CreateLanding();
            while (c.Board.Tiles.Count < 30)
                c.Board.Tiles.Add(new MainGameTile { Index = c.Board.Tiles.Count });
            c.SetDistanceFn((a, b) => System.Math.Abs(a - b));
            c.StartMainGame();
            return c;
        }

        static MainGameColony UnpoweredProcessorColony()
        {
            var c = VoiceColony();
            c.DebugPlaceComplete(2, MainGameBuildingId.Oxygen);
            Assert.IsTrue(MainGameNoPowerMarker.ShowsFor(c, 2), "setup: the NO POWER marker condition holds");
            return c;
        }

        static string QueuedKey()
        {
            var line = MainGameRadioChatter.Tick();
            return line?.Key;
        }

        [Test]
        public void Nag_ProcessorUnpowered_UsesTheMarkerCondition_AndStopsOncePowered()
        {
            float t = 0f;
            MainGameRadioChatter.Now = () => t;
            var c = UnpoweredProcessorColony();
            Assert.IsTrue(MainGameColonistVoice.ProcessorUnpowered(c));
            Assert.AreEqual(MainGameColonistVoice.Issue.Processor, MainGameColonistVoice.Poll(c));
            Assert.AreEqual(1, MainGameRadioChatter.QueueCount);
            var line = MainGameRadioChatter.Tick();
            Assert.AreEqual("no-power", line.Key);
            Assert.IsTrue(line.Nag, "nags carry the subtitle flag");
            StringAssert.StartsWith("no-power_", line.VoiceId);
            StringAssert.StartsWith("[", line.Display);

            c.DebugPlaceComplete(3, MainGameBuildingId.Solar);
            Assert.IsFalse(MainGameColonistVoice.ProcessorUnpowered(c), "powered: nothing to nag about");
            t = 500f;
            Assert.AreEqual(MainGameColonistVoice.Issue.None, MainGameColonistVoice.Poll(c));
            Assert.AreEqual(0, MainGameRadioChatter.QueueCount);
        }

        [Test]
        public void Nag_ProcessorUnpowered_NoProcessorOrUnfinished_StaysQuiet()
        {
            var c = VoiceColony();
            Assert.IsFalse(MainGameColonistVoice.ProcessorUnpowered(c), "no processor placed");
            Assert.AreEqual(MainGameColonistVoice.Issue.None, MainGameColonistVoice.Poll(c));
        }

        [Test]
        public void Nag_ProcessorUrgent_WhileTheContractGracePeriodRuns()
        {
            float t = 0f;
            MainGameRadioChatter.Now = () => t;
            var c = VoiceColony();
            c.DebugSetProgress(4, 11);
            c.Unlocked.Add(MainGameBuildingId.Solar);
            c.Board.At(20).Feature = MainGameFeature.Ice; c.Board.At(20).DepositLeft = 40; c.Board.At(20).Revealed = true;
            c.Board.FirstIceTiles.Clear(); c.Board.FirstIceTiles.Add(20);
            c.Board.At(25).Feature = MainGameFeature.Ice; c.Board.At(25).DepositLeft = 40; c.Board.At(25).Revealed = true;
            c.RefreshSecondIceTiles();
            c.DebugPlaceComplete(2, MainGameBuildingId.Oxygen);
            c.DebugPlaceComplete(26, MainGameBuildingId.Aquifer);
            c.DebugPlaceComplete(1, MainGameBuildingId.Greenhouse);
            c.DebugPlaceComplete(3, MainGameBuildingId.Greenhouse);
            c.DebugPlaceComplete(4, MainGameBuildingId.Greenhouse);
            int have = c.GetStock(MainGameResourceId.Minerals);
            if (have > 4) c.TrySpendStock(MainGameResourceId.Minerals, have - 4); // no way left to fund a fix
            c.DebugSetCrew(MainGameData.SatisfactionStart, MainGameData.FaithStart);
            c.DebugSetOxygen(400);
            Assert.IsFalse(MainGameColonistVoice.ProcessorUrgent(c), "before the first warning there is no grace period yet");
            c.EndWeek();
            Assert.GreaterOrEqual(c.StormPowerGraceLeft, 0, "setup: CONTRACT AT RISK is running");
            Assert.IsTrue(MainGameColonistVoice.ProcessorUrgent(c));
            c.DebugSetOxygen(400);
            Assert.IsTrue((MainGameColonistVoice.Poll(c) & MainGameColonistVoice.Issue.ProcessorUrgent) != 0);
            Assert.AreEqual("no-power-urgent", QueuedKey());
        }

        [Test]
        public void Nag_Cooldown_IsRealTime_NotGameTime()
        {
            float t = 0f;
            MainGameRadioChatter.Now = () => t;
            var c = UnpoweredProcessorColony();
            Assert.AreEqual("no-power", QueuedKeyAfter(c));
            // A 100,000x sim fires this every real second: still only one line per cooldown.
            for (int i = 1; i < 59; i++)
            {
                t = i;
                MainGameColonistVoice.Poll(c);
                Assert.AreEqual(0, MainGameRadioChatter.QueueCount, "inside the " + MainGameRadioChatter.NagProcessorCooldown + " s cooldown at t=" + i);
            }
            t = MainGameRadioChatter.NagProcessorCooldown + 1f;
            Assert.AreEqual(MainGameColonistVoice.Issue.Processor, MainGameColonistVoice.Poll(c), "cooldown over: nag again");
            Assert.AreEqual(1, MainGameRadioChatter.QueueCount);
        }

        static string QueuedKeyAfter(MainGameColony c)
        {
            MainGameColonistVoice.Poll(c);
            return QueuedKey();
        }

        [Test]
        public void Nag_Cooldowns_AreBetween45And90Seconds()
        {
            foreach (float s in new[]
            {
                MainGameRadioChatter.NagProcessorCooldown, MainGameRadioChatter.NagProcessorUrgentCooldown,
                MainGameRadioChatter.NagAirCooldown, MainGameRadioChatter.NagFoodCooldown
            })
                Assert.That(s, Is.InRange(45f, 90f));
        }

        [Test]
        public void Nag_LowAir_SpeaksWhenUnderTwoWeeks_AndNotWhenStocked()
        {
            float t = 0f;
            MainGameRadioChatter.Now = () => t;
            var c = VoiceColony();
            Assert.IsFalse(MainGameColonistVoice.AirLow(c), "landing air is about 8 weeks");
            Assert.AreEqual(MainGameColonistVoice.Issue.None, MainGameColonistVoice.Poll(c));
            c.DebugSetOxygen(c.O2Need()); // one week left
            Assert.IsTrue(MainGameColonistVoice.AirLow(c));
            Assert.AreEqual(MainGameColonistVoice.Issue.Air, MainGameColonistVoice.Poll(c));
            Assert.AreEqual("low-air", QueuedKey());
        }

        [Test]
        public void Nag_LowAir_StaysQuietWhileTheStockIsRising()
        {
            float t = 0f;
            MainGameRadioChatter.Now = () => t;
            var c = VoiceColony();
            c.DebugSetOxygen(c.O2Need());
            MainGameColonistVoice.Observe(c);
            c.DebugSetOxygen(c.O2Need() + 1); // a processor is catching up
            Assert.AreEqual(MainGameColonistVoice.Issue.None, MainGameColonistVoice.Poll(c));
            c.DebugSetOxygen(c.O2Need()); // and falling again
            Assert.AreEqual(MainGameColonistVoice.Issue.Air, MainGameColonistVoice.Poll(c));
        }

        [Test]
        public void Nag_LowFood_UsesTheTwoWeekRationsLine()
        {
            float t = 0f;
            MainGameRadioChatter.Now = () => t;
            var c = VoiceColony();
            Assert.IsFalse(MainGameColonistVoice.FoodLow(c));
            Assert.AreEqual(MainGameColonistVoice.Issue.None, MainGameColonistVoice.Poll(c));
            c.DebugSetRations(10);
            Assert.IsTrue(MainGameColonistVoice.FoodLow(c));
            Assert.AreEqual(MainGameColonistVoice.Issue.Food, MainGameColonistVoice.Poll(c));
            Assert.AreEqual("low-food", QueuedKey());
        }

        [Test]
        public void Nag_NeverTwoAtOnce_IssuesTakeTurnsAtLeastFifteenSecondsApart()
        {
            float t = 0f;
            MainGameRadioChatter.Now = () => t;
            var c = UnpoweredProcessorColony();
            c.DebugSetOxygen(1);
            c.DebugSetRations(5);
            MainGameColonistVoice.Poll(c);
            Assert.AreEqual(1, MainGameRadioChatter.QueueCount, "three problems, one line queued");
            Assert.IsNotNull(MainGameRadioChatter.Tick());
            t = 3f;
            MainGameColonistVoice.Poll(c);
            Assert.AreEqual(0, MainGameRadioChatter.QueueCount, "inside the global gap nothing else is queued");
            Assert.IsNull(MainGameRadioChatter.Tick());
            t = MainGameRadioChatter.NagGlobalGapSeconds + 0.5f;
            MainGameColonistVoice.Poll(c);
            Assert.AreEqual(1, MainGameRadioChatter.QueueCount, "after the gap the next issue gets its turn");
            Assert.IsNotNull(MainGameRadioChatter.Tick());
            Assert.AreEqual(0, MainGameRadioChatter.QueueCount);
        }

        [Test]
        public void Nag_NothingWhilePaused_AndAQueuedNagIsDroppedWhenThePlayerPauses()
        {
            float t = 0f;
            bool paused = true;
            MainGameRadioChatter.Now = () => t;
            MainGameRadioChatter.IsPaused = () => paused;
            var c = UnpoweredProcessorColony();
            Assert.AreEqual(MainGameColonistVoice.Issue.None, MainGameColonistVoice.Poll(c), "paused: no nag");
            Assert.AreEqual(0, MainGameRadioChatter.QueueCount);

            paused = false;
            Assert.AreEqual(MainGameColonistVoice.Issue.Processor, MainGameColonistVoice.Poll(c));
            paused = true;
            Assert.IsNull(MainGameRadioChatter.Tick(), "a nag waiting in the queue does not play once paused");
            Assert.AreEqual(0, MainGameRadioChatter.QueueCount, "and is dropped, not saved for later");
        }

        [Test]
        public void Nag_PauseDoesNotSilenceOrdinaryRadio()
        {
            float t = 0f;
            MainGameRadioChatter.Now = () => t;
            MainGameRadioChatter.IsPaused = () => true;
            MainGameRadioChatter.Push(MainGameRadioChatter.Priority.Info, "ice-found", "Ava Reyes", "Surveyor", "Ice confirmed!");
            var line = MainGameRadioChatter.Tick();
            Assert.IsNotNull(line, "the opening Mara briefing and build callouts still play on a paused clock");
            Assert.IsFalse(line.Nag);
        }

        [Test]
        public void Nag_WeeklyLogHooks_ShareTheAirAndFoodCooldowns()
        {
            float t = 0f;
            MainGameRadioChatter.Now = () => t;
            var c = VoiceColony();
            Assert.IsTrue(MainGameRadioChatter.OnLowAir(c));
            Assert.IsNotNull(MainGameRadioChatter.Tick());
            t = 20f;
            MainGameRadioChatter.OnWeekLog(c, new System.Collections.Generic.List<string> { "AIR CRITICAL: not enough oxygen" });
            Assert.IsFalse(MainGameRadioChatter.OnLowAir(c), "same issue inside its cooldown");
            for (int i = 0; i < 4; i++)
            {
                t += 3f;
                var shown = MainGameRadioChatter.Tick();
                Assert.IsTrue(shown == null || shown.Key != "low-air", "the weekly log adds no second air line");
            }
        }

        [Test]
        public void Nag_Clips_ExistForEveryVoice_AndStayShort()
        {
            string[] slots = { "lessac", "amy", "kristin", "ryan", "joe", "hfc_male", "alan" };
            foreach (string key in new[] { "no-power", "no-power-urgent" })
                for (int i = 0; i < 4; i++)
                    foreach (string slot in slots)
                    {
                        var clip = UnityEngine.Resources.Load<UnityEngine.AudioClip>(MainGameRadioChatter.ClipResourcePath(key + "_" + i, slot));
                        Assert.IsNotNull(clip, key + "_" + i + "__" + slot);
                        Assert.Less(clip.length, 4f, key + "_" + i + "__" + slot);
                    }
        }
        [Test]
        public void QuindarTones_AreCleanApolloBeeps()
        {
            const int sr = 44100;
            var intro = MainGameRadioChatter.CreateQuindarSamples(MainGameRadioChatter.QuindarIntroHz,
                MainGameRadioChatter.QuindarSeconds, MainGameRadioChatter.QuindarFadeSeconds, sr);
            var outro = MainGameRadioChatter.CreateQuindarSamples(MainGameRadioChatter.QuindarOutroHz,
                MainGameRadioChatter.QuindarSeconds, MainGameRadioChatter.QuindarFadeSeconds, sr);
            Assert.That(MainGameRadioChatter.QuindarSeconds, Is.InRange(0.18f, 0.22f));
            Assert.AreEqual(Mathf.RoundToInt(sr * MainGameRadioChatter.QuindarSeconds), intro.Length);
            foreach (var s in new[] { intro, outro })
            {
                Assert.Less(Mathf.Abs(s[0]), 1e-4f, "fades in from silence (no click)");
                Assert.Less(Mathf.Abs(s[s.Length - 1]), 1e-4f, "fades out to silence (no click)");
                float peak = 0f;
                foreach (float v in s) peak = Mathf.Max(peak, Mathf.Abs(v));
                Assert.That(peak, Is.InRange(0.45f, 0.5001f), "tasteful level, never clipping");
                // 10 ms fade: 5 ms in, the envelope is about half way.
                int f = Mathf.RoundToInt(sr * MainGameRadioChatter.QuindarFadeSeconds);
                float early = 0f;
                for (int i = 0; i < f / 4; i++) early = Mathf.Max(early, Mathf.Abs(s[i]));
                Assert.Less(early, 0.1f, "soft attack");
            }
            Assert.AreEqual(2525f, CrossingHz(intro, sr), 12f, "intro is the 2525 Hz key-down tone");
            Assert.AreEqual(2475f, CrossingHz(outro, sr), 12f, "outro is the 2475 Hz key-up tone");
        }

        static float CrossingHz(float[] s, int sr)
        {
            int a = s.Length / 10, b = s.Length - s.Length / 10, n = 0;
            int first = -1, last = -1;
            for (int i = a + 1; i < b; i++)
                if ((s[i - 1] < 0f) != (s[i] < 0f))
                {
                    if (first < 0) first = i;
                    last = i;
                    n++;
                }
            if (n < 2) return 0f;
            return (n - 1) / 2f / ((last - first) / (float)sr);
        }
    }
}
