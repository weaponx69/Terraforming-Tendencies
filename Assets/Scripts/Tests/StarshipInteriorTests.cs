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
}
