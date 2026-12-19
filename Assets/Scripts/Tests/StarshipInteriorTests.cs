using UnityEngine;
using System.Collections.Generic;
using NUnit.Framework;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.UI;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK item 30 step (a) (Brian t75u, 2026-12-05): the Starship cutaway's fixed landing layout.</summary>
    public class StarshipInteriorTests
    {
        [Test]
        public void Layout_IsThreeDecksByFiveBays_EachCellOnce()
        {
            var bays = StarshipInteriorLayout.Bays;
            Assert.AreEqual(15, bays.Count);
            Assert.AreEqual(3, StarshipInteriorLayout.Decks);
            Assert.AreEqual(5, StarshipInteriorLayout.BaysPerDeck);
            var seen = new HashSet<int>();
            for (int i = 0; i < bays.Count; i++)
            {
                var b = bays[i];
                Assert.That(b.Deck, Is.InRange(0, 2));
                Assert.That(b.Bay, Is.InRange(0, 4));
                Assert.IsTrue(seen.Add(b.Deck * 5 + b.Bay), $"cell {b.Deck},{b.Bay} twice");
                Assert.AreEqual(i, b.Deck * 5 + b.Bay, "listed deck by deck, forward to aft");
                Assert.IsFalse(string.IsNullOrEmpty(b.Name));
                Assert.IsFalse(string.IsNullOrEmpty(b.Sub));
                Assert.IsFalse(string.IsNullOrEmpty(b.Description));
            }
        }

        [Test]
        public void LockedRooms_AreBridgeCrewDeckRestBayLounge_WithLockedNumbers()
        {
            Assert.AreEqual(1, StarshipInteriorLayout.Count(StarshipBayKind.Bridge));
            Assert.AreEqual(2, StarshipInteriorLayout.Count(StarshipBayKind.CrewDeck));
            Assert.AreEqual(1, StarshipInteriorLayout.Count(StarshipBayKind.RestBay));
            Assert.AreEqual(1, StarshipInteriorLayout.Count(StarshipBayKind.Lounge));
            Assert.AreEqual(0, StarshipInteriorLayout.Count(StarshipBayKind.EngineSkirt), "the skirt is not a grid bay");

            Assert.AreEqual(StarshipBayKind.Bridge, StarshipInteriorLayout.At(0, 0).Kind, "bridge sits forward, by the nose");
            foreach (var b in StarshipInteriorLayout.Bays)
            {
                if (b.Kind == StarshipBayKind.RestBay) StringAssert.Contains("Recovery bay", b.Sub);
                if (b.Kind == StarshipBayKind.Lounge) StringAssert.Contains($"{MainGameData.CommandPostRestSeats} day-off seats", b.Sub);
                if (b.Kind == StarshipBayKind.CrewDeck) StringAssert.Contains($"all {MainGameData.StartColonists}", b.Description);
                Assert.AreEqual(b.Kind != StarshipBayKind.PackedCargo, b.Locked);
            }
            Assert.AreEqual(0, MainGameData.CommandPostRestBunks, "superseded by Brian t84u: the 4 non-bed rest bunks are gone, the ship has 12 bunks that count as beds");
            Assert.AreEqual(12, MainGameData.ShipStartBunks);
            Assert.AreEqual(12, MainGameData.CommandPostRestSeats, "locked: 12 seats");
        }

        [Test]
        public void RemainingBays_ArePackedColonyKitCargo_AndEngineSkirtIsUnusable()
        {
            Assert.AreEqual(10, StarshipInteriorLayout.Count(StarshipBayKind.PackedCargo));
            foreach (var b in StarshipInteriorLayout.Bays)
                if (b.Packed) StringAssert.Contains("colony kit", b.Description);
            var skirt = StarshipInteriorLayout.EngineSkirt;
            Assert.AreEqual(StarshipBayKind.EngineSkirt, skirt.Kind);
            Assert.IsFalse(skirt.Locked);
            Assert.IsFalse(skirt.Packed);
            StringAssert.Contains("Unusable", skirt.Sub);
        }

        [Test]
        public void Escape_IsNotConsumed_WhenTheCutawayIsClosed()
        {
            MainGameStarshipInteriorUI.Close();
            Assert.IsFalse(MainGameStarshipInteriorUI.IsOpen);
            Assert.IsFalse(MainGameStarshipInteriorUI.ConsumeEscape());
        }
    }


    /// <summary>PK 42D v2 (Brian t548u, 2026-12-12): two-deck Starship habitat with a nosecone flight deck, stair and jumpsuits.</summary>
    public class StarshipInteriorDeckTests
    {
        static MainGameColonist C(int id, int fatigue = 30, int morale = 60) =>
            new MainGameColonist { Id = id, Name = "C" + id, Fatigue = fatigue, Morale = morale };

        static void OnDeck(Vector3 p, string what, float far = 1f)
        {
            Assert.IsTrue(StarshipInteriorDeck.InsideHull(p + Vector3.up * 0.1f), what + " feet inside the hull");
            Assert.IsTrue(StarshipInteriorDeck.InsideHull(p + Vector3.up * 1.8f), what + " head inside the hull");
        }

        [Test]
        public void TwoDecks_AllRooms_AndCockpitInTheNose_FitTheHull()
        {
            var all = (StarshipRoom[])System.Enum.GetValues(typeof(StarshipRoom));
            foreach (var r in all) Assert.That(StarshipInteriorDeck.Index(r), Is.GreaterThanOrEqualTo(0), r + " is laid out");
            foreach (var r in new[] { StarshipRoom.Hydroponics, StarshipRoom.RestBay, StarshipRoom.Airlock, StarshipRoom.Galley, StarshipRoom.StairHall })
                Assert.AreEqual(0, StarshipInteriorDeck.DeckOf(r), r + " on the lower deck");
            foreach (var r in new[] { StarshipRoom.Bunks, StarshipRoom.Lounge, StarshipRoom.Cockpit })
                Assert.AreEqual(1, StarshipInteriorDeck.DeckOf(r), r + " on the upper deck");
            Assert.That(StarshipInteriorDeck.Spec(StarshipRoom.Cockpit).X0, Is.GreaterThanOrEqualTo(GameDevTV.RTS.Units.StarshipCommandPostMesh.NoseStartX), "flight deck is in the nosecone");
            Assert.That(StarshipInteriorDeck.DeckGap, Is.GreaterThan(StarshipInteriorDeck.HeadClear + 0.2f), "standing room on the lower deck");
            Assert.AreEqual(StarshipRoom.Airlock, StarshipInteriorDeck.RoomAt(new Vector3(0f, StarshipInteriorDeck.LowerY, 0f)), "vestibule at the hatch");
            foreach (var spec in StarshipInteriorDeck.Rooms)
            {
                float hw = StarshipInteriorDeck.RoomHalfWidth(spec.Room);
                Assert.Greater(hw, 1.0f, spec.Room + " wide enough");
                for (int s = 0; s < StarshipInteriorDeck.SlotsPerRoom; s++)
                    foreach (float far in new[] { 1f, -1f })
                    {
                        var p = StarshipInteriorDeck.Slot(spec.Room, s, far);
                        Assert.AreEqual(spec.Room, StarshipInteriorDeck.RoomAt(p), $"{spec.Room} slot {s} in its own room");
                        OnDeck(p, $"{spec.Room} slot {s}");
                        Assert.That(Vector3.Distance(p, StarshipInteriorDeck.Clamp(p, far)), Is.LessThan(1e-3f), $"{spec.Room} slot {s} walkable");
                    }
            }
            // Every walkable spot along both decks keeps feet and head inside RadiusAt(x).
            for (int deck = 0; deck < 2; deck++)
                for (float x = StarshipInteriorDeck.AftX; x <= StarshipInteriorDeck.DeckXMax(deck); x += 0.5f)
                    foreach (float z in new[] { -9f, 0f, 9f })
                        OnDeck(StarshipInteriorDeck.Clamp(new Vector3(x, StarshipInteriorDeck.DeckY(deck), z), 1f), $"deck {deck} x {x}");
        }

        [Test]
        public void Stair_JoinsTheDecks_AndBothDecksClamp()
        {
            float mid = (StarshipInteriorDeck.BandLo + StarshipInteriorDeck.BandHi) * 0.5f;
            // Walk up from the lower deck, along the stair, onto the upper deck.
            var p = new Vector3(StarshipInteriorDeck.RampBottomX + 0.4f, StarshipInteriorDeck.LowerY, mid);
            for (int i = 0; i < 200; i++) p = StarshipInteriorDeck.Clamp(p, p + Vector3.left * 0.05f, 1f);
            Assert.AreEqual(StarshipInteriorDeck.UpperY, p.y, 1e-4f, "reached the upper deck");
            Assert.AreEqual(1, StarshipInteriorDeck.DeckAtY(p.y));
            // And back down.
            for (int i = 0; i < 200; i++) p = StarshipInteriorDeck.Clamp(p, p + Vector3.right * 0.05f, 1f);
            Assert.AreEqual(StarshipInteriorDeck.LowerY, p.y, 1e-4f, "back on the lower deck");
            // Upper deck: walking sideways into the stair well stops at its rail.
            var u = new Vector3(-6.5f, StarshipInteriorDeck.UpperY, -1.5f);
            for (int i = 0; i < 80; i++) u = StarshipInteriorDeck.Clamp(u, u + Vector3.forward * 0.05f, 1f);
            Assert.AreEqual(StarshipInteriorDeck.UpperY, u.y, 1e-4f, "no fall into the well");
            Assert.That(u.z, Is.LessThan(StarshipInteriorDeck.BandLo));
            // Lower deck: no walking in under the stair from the side.
            var l = new Vector3(-6.5f, StarshipInteriorDeck.LowerY, -1.5f);
            for (int i = 0; i < 80; i++) l = StarshipInteriorDeck.Clamp(l, l + Vector3.forward * 0.05f, 1f);
            Assert.AreEqual(StarshipInteriorDeck.LowerY, l.y, 1e-4f);
            Assert.That(l.z, Is.LessThan(StarshipInteriorDeck.BandLo));
            // Wild points land on a deck, inside the hull, both decks and both cut sides.
            foreach (float far in new[] { 1f, -1f })
                foreach (var w in new[] { new Vector3(100f, -3f, 50f), new Vector3(-100f, 20f, -50f), new Vector3(14f, 6f, 9f), new Vector3(0f, 0f, -30f), new Vector3(30f, 9f, 0f) })
                {
                    var q = StarshipInteriorDeck.Clamp(w, far);
                    Assert.That(StarshipInteriorDeck.Level(q), Is.LessThan(2), "on a deck");
                    OnDeck(q, w.ToString());
                }
            // Bulkheads stop walkers away from the doorway; the corridor door is open.
            float b = StarshipInteriorDeck.Bulkheads(0)[0];
            var s0 = new Vector3(b - 0.6f, StarshipInteriorDeck.LowerY, 1.5f);
            var s1 = StarshipInteriorDeck.Clamp(s0, s0 + Vector3.right * 1.2f, 1f);
            Assert.That(s1.x, Is.LessThan(b - StarshipInteriorDeck.BulkheadHalf));
            var c0 = new Vector3(b - 0.6f, StarshipInteriorDeck.LowerY, StarshipInteriorDeck.CorridorZ);
            Assert.That(StarshipInteriorDeck.Clamp(c0, c0 + Vector3.right * 1.2f, 1f).x, Is.GreaterThan(b));
        }

        [Test]
        public void Brain_RoutesToLowerAndUpperDecks_IncludingTheFlightDeck()
        {
            var hungry = C(1); hungry.Hungry = true;
            var sick = C(2); sick.SickWeeksLeft = 2;
            var spent = C(4, fatigue: 85);
            var social = C(5); social.Sociability = 5;
            var watch = C(6); watch.Sociability = 5;
            Assert.AreEqual(StarshipRoom.Galley, StarshipInteriorDeck.RoomFor(MainGameColonistBrain.Evaluate(hungry, false).Aboard, hungry.Id));
            Assert.AreEqual(StarshipRoom.RestBay, StarshipInteriorDeck.RoomFor(MainGameColonistBrain.Evaluate(sick, false).Aboard, sick.Id));
            Assert.AreEqual(StarshipRoom.Bunks, StarshipInteriorDeck.RoomFor(MainGameColonistBrain.Evaluate(spent, false).Aboard, spent.Id));
            Assert.AreEqual(StarshipRoom.Lounge, StarshipInteriorDeck.RoomFor(MainGameColonistBrain.Evaluate(social, true).Aboard, social.Id));
            Assert.AreEqual(StarshipRoom.Cockpit, StarshipInteriorDeck.RoomFor(MainGameColonistBrain.Evaluate(watch, true).Aboard, watch.Id), "every third Lounge-goer stands watch");
            // Healthy crew still fill the lower deck: a grower at the racks, a mess seat, watch and lounge unchanged.
            Assert.AreEqual(StarshipRoom.Hydroponics, StarshipInteriorDeck.LivingRoom(ColonistAboardSpot.Lounge, 8, true));
            Assert.AreEqual(StarshipRoom.Galley, StarshipInteriorDeck.LivingRoom(ColonistAboardSpot.Lounge, 4, false));
            Assert.AreEqual(StarshipRoom.Lounge, StarshipInteriorDeck.LivingRoom(ColonistAboardSpot.Lounge, social.Id, false));
            Assert.AreEqual(StarshipRoom.Cockpit, StarshipInteriorDeck.LivingRoom(ColonistAboardSpot.Lounge, watch.Id, true));
            Assert.AreEqual(StarshipRoom.Galley, StarshipInteriorDeck.LivingRoom(ColonistAboardSpot.Galley, 8, true));
            // Entry at the lower-deck vestibule, route up the stair to the cockpit stays walkable.
            var path = new List<Vector3>();
            Vector3 from = StarshipInteriorDeck.Entry(1f), to = StarshipInteriorDeck.Slot(StarshipRoom.Cockpit, 0, 1f);
            StarshipInteriorDeck.PathTo(from, to, 1f, path);
            Assert.AreEqual(to, path[path.Count - 1]);
            bool climbed = false;
            Vector3 prev = from;
            foreach (var p in path)
            {
                OnDeck(p, "route point");
                if (p.y > prev.y + 1f) climbed = true;
                prev = p;
            }
            Assert.IsTrue(climbed, "goes up the stair");
        }

        [Test]
        public void Possess_StaysAboard_OnEitherDeck_AndOpensTheCutaway()
        {
            foreach (float far in new[] { 1f, -1f })
                foreach (var room in new[] { StarshipRoom.Galley, StarshipRoom.Cockpit })
                {
                    var p = StarshipInteriorDeck.PossessStart(StarshipInteriorDeck.Slot(room, 1, far), far, out bool open);
                    Assert.IsTrue(open);
                    Assert.AreEqual(room, StarshipInteriorDeck.RoomAt(p));
                    OnDeck(p, room.ToString());
                }
            var outside = StarshipInteriorDeck.PossessStart(new Vector3(0f, 0f, -12f), 1f, out bool o2);
            Assert.IsTrue(o2);
            OnDeck(outside, "never pulled out onto Mars");
        }

        [Test]
        public void Jumpsuit_Indoors_EvaSuitOutdoors()
        {
            Assert.IsTrue(ColonistJumpsuit.WearsJumpsuit(true));
            Assert.IsFalse(ColonistJumpsuit.WearsJumpsuit(false));
            var suitGo = new GameObject("suit");
            var partGo = new GameObject("part");
            try
            {
                var suit = suitGo.AddComponent<MeshRenderer>();
                var part = partGo.AddComponent<MeshRenderer>();
                var parts = new List<Renderer> { part };
                ColonistJumpsuit.Apply(suit, parts, shown: true, indoor: true);
                Assert.IsTrue(suit.forceRenderingOff, "helmet, visor and backpack hidden aboard");
                Assert.IsTrue(suit.enabled, "shown flag kept");
                Assert.IsTrue(part.enabled, "jumpsuit drawn aboard");
                ColonistJumpsuit.Apply(suit, parts, shown: false, indoor: true);
                Assert.IsFalse(part.enabled, "hidden colonist draws nothing");
                ColonistJumpsuit.Apply(suit, parts, shown: true, indoor: false);
                Assert.IsFalse(suit.forceRenderingOff, "EVA suit back outside");
                Assert.IsFalse(part.enabled, "no jumpsuit outside");
            }
            finally
            {
                Object.DestroyImmediate(suitGo);
                Object.DestroyImmediate(partGo);
            }
        }
    }
}
