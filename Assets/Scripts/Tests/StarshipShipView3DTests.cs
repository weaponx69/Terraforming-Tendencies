using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.UI;
using NUnit.Framework;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    /// <summary>PK 42D v4 (Brian t550u / t555u): the 3D Starship replaces the flat Enter Ship map.</summary>
    public class StarshipShipView3DTests
    {
        [TearDown]
        public void TearDown()
        {
            MainGameShipView3D.Close();
            if (MainGameShipView3D.Instance != null) Object.DestroyImmediate(MainGameShipView3D.Instance.gameObject);
            var canvas = GameObject.Find("ShipView3DCanvas");
            if (canvas != null) Object.DestroyImmediate(canvas);
            MainGameShipView3D.TestBypass = false;
            MainGameShipView3D.TestColony = null;
            foreach (var n in new[] { "MainGameHUD_Canvas", "SectorTravelCanvas" }) { var g = GameObject.Find(n); if (g != null) Object.DestroyImmediate(g); }
        }

        [Test]
        public void EveryOldMapBay_HasItsOwn3DZone_InsideTheHull()
        {
            Assert.AreEqual(StarshipInteriorLayout.BayCount, StarshipBayMap3D.Zones.Length);
            for (int i = 0; i < StarshipInteriorLayout.BayCount; i++)
            {
                Assert.IsTrue(StarshipBayMap3D.TryGet(i, out var z), "bay " + i);
                Assert.AreEqual(i, z.Bay);
                Assert.Less(z.X0, z.X1);
                Assert.That(z.Level, Is.InRange(-1, 1));
                float y = StarshipBayMap3D.FloorY(z.Level) + StarshipBayMap3D.Height(z.Level) * 0.5f;
                foreach (float x in new[] { z.X0 + 0.1f, z.CenterX, z.X1 - 0.1f })
                    Assert.IsTrue(StarshipInteriorDeck.InsideHull(new Vector3(x, y, 0f)), $"bay {i} ({StarshipInteriorLayout.Bays[i].Name}) at x {x} is inside the hull");
                for (int j = i + 1; j < StarshipInteriorLayout.BayCount; j++)
                {
                    var o = StarshipBayMap3D.Zones[j];
                    if (o.Level != z.Level) continue;
                    Assert.IsTrue(o.X1 <= z.X0 + 0.001f || o.X0 >= z.X1 - 0.001f, $"bays {i} and {j} overlap");
                }
            }
            // The landing rooms sit in the matching 3D rooms.
            Assert.AreEqual(StarshipRoom.Cockpit, RoomAtZone(0), "Bridge = nosecone flight deck");
            Assert.AreEqual(StarshipRoom.Lounge, RoomAtZone(1));
            Assert.AreEqual(StarshipRoom.Bunks, RoomAtZone(5));
            Assert.AreEqual(StarshipRoom.Bunks, RoomAtZone(6));
            Assert.AreEqual(StarshipRoom.RestBay, RoomAtZone(7));
            Assert.AreEqual(StarshipRoom.Hydroponics, RoomAtZone(MainGameColony.HydroponicsKitBayIndex));
            Assert.AreEqual(StarshipRoom.Hydroponics, RoomAtZone(MainGameColony.HydroponicsKitBayIndex2));
            StarshipBayMap3D.TryGet(1, out var lounge);
            Assert.That(StarshipFurniture.LoungeSofaX, Is.InRange(lounge.X0, lounge.X1), "the sofa is in the Lounge bay");
            // t565u (Brian: "random quarters between the lounge and cockpit"): all four Crew Quarters live downstairs in the hold;
            // the upper deck holds only the Crew Deck bunks, the stair landing, the Lounge and the flight deck.
            foreach (int q in MainGameColony.CrewQuartersBayIndices)
            {
                Assert.IsTrue(StarshipBayMap3D.TryGet(q, out var qz));
                Assert.AreEqual(StarshipBayMap3D.HoldLevel, qz.Level, "quarters " + q + " sit in the lower hold");
                Assert.IsTrue(StarshipBayMap3D.IsHoldBay(q));
            }
            StarshipBayMap3D.TryGet(0, out var bridgeZ);
            Assert.That(lounge.X1, Is.LessThanOrEqualTo(bridgeZ.X0 + 0.001f), "Lounge runs straight into the flight deck, nothing between");
            foreach (var uz in StarshipBayMap3D.Zones)
                if (uz.Level == 1 && uz.Bay != 0 && uz.Bay != 1)
                    Assert.Less(uz.X1, lounge.X0 + 0.001f + 17.5f, "only crew-deck bunks sit aft of the lounge on the upper deck");
        }

        [Test]
        public void AnyCrewQuartersBay_SwitchesToTheLowerDeckAndHoldView()
        {
            MainGameShipView3D.TestBypass = true;
            MainGameStarshipInteriorUI.Open();
            foreach (int q in MainGameColony.CrewQuartersBayIndices)
            {
                MainGameShipView3D.SetView(MainGameShipView3D.DeckView.AllDecks);
                MainGameShipView3D.Select(q);
                Assert.AreEqual(MainGameShipView3D.DeckView.LowerAndHold, MainGameShipView3D.View, "quarters " + q + " opens the lower deck and hold view");
            }
            MainGameShipView3D.Close();
        }

        static StarshipRoom RoomAtZone(int bay)
        {
            StarshipBayMap3D.TryGet(bay, out var z);
            return StarshipInteriorDeck.RoomAt(new Vector3(z.CenterX, StarshipBayMap3D.FloorY(z.Level), 0f));
        }

        [Test]
        public void EnterShip_Opens3DView_NotTheFlatMap_AndEscRestores()
        {
            MainGameShipView3D.TestBypass = true;
            MainGameStarshipInteriorUI.Open();
            Assert.IsTrue(MainGameShipView3D.IsOpen, "Enter Ship opens the 3D ship view");
            Assert.IsFalse(MainGameStarshipInteriorUI.IsOpen, "the flat conceptual map stays shut");
            MainGameShipView3D.SetView(MainGameShipView3D.DeckView.LowerAndHold);
            Assert.AreEqual(MainGameShipView3D.DeckView.LowerAndHold, MainGameShipView3D.View);
            MainGameShipView3D.Select(MainGameColony.HydroponicsKitBayIndex);
            Assert.AreEqual(MainGameColony.HydroponicsKitBayIndex, MainGameShipView3D.SelectedBay);
            Assert.IsTrue(MainGameStarshipInteriorUI.ConsumeEscape(), "first Esc closes the build card");
            Assert.IsTrue(MainGameShipView3D.IsOpen);
            Assert.AreEqual(-1, MainGameShipView3D.SelectedBay);
            Assert.IsTrue(MainGameStarshipInteriorUI.ConsumeEscape(), "next Esc leaves the ship");
            Assert.IsFalse(MainGameShipView3D.IsOpen);
            Assert.AreEqual(-1, MainGameShipView3D.SelectedBay);
            Assert.AreEqual(MainGameShipView3D.DeckView.AllDecks, MainGameShipView3D.View);
            Assert.IsFalse(MainGameStarshipInteriorUI.ConsumeEscape(), "next Esc is the pause menu's again");
        }

        [Test]
        public void ClickingIntoTheShip_PicksTheBayUnderTheRay()
        {
            foreach (int bay in new[] { 0, 7, MainGameColony.HydroponicsKitBayIndex, 12, 8 })
            {
                var c = StarshipBayMap3D.Center(bay, 1f);
                var from = new Vector3(c.x, c.y, -12f); // camera on the open (near) side
                Assert.AreEqual(bay, StarshipBayMap3D.Pick(from, Vector3.forward, true), "bay " + bay);
            }
            StarshipBayMap3D.TryGet(0, out var bridge);
            var bc = StarshipBayMap3D.Center(0, 1f);
            Assert.AreEqual(-1, StarshipBayMap3D.Pick(new Vector3(bc.x, bc.y, -12f), Vector3.forward, false), "lifted upper deck can't be clicked");
        }

        [Test]
        public void FittingFrom3D_MatchesTheOldMap_AndDrawsTheModule()
        {
            var direct = MainGameColony.CreateLanding(); direct.StartMainGame();
            var via3D = MainGameColony.CreateLanding(); via3D.StartMainGame();
            int rack = MainGameColony.HydroRackForBay(MainGameColony.HydroponicsKitBayIndex);
            Assert.IsTrue(direct.TryStartHydroRackFit(rack, out string why), why);
            Assert.AreEqual(StarshipModuleStage.HydroKit, StarshipBayModules3D.StageOf(via3D, MainGameColony.HydroponicsKitBayIndex, out _));
            Assert.IsNotNull(MainGameShipView3D.ActionLabel(via3D, MainGameColony.HydroponicsKitBayIndex), "the kit offers a FIT button");
            string status = MainGameShipView3D.RunAction(via3D, MainGameColony.HydroponicsKitBayIndex);
            StringAssert.Contains("FITTING", status);
            Assert.AreEqual(direct.HydroRackStateOf(rack), via3D.HydroRackStateOf(rack));
            Assert.AreEqual(direct.HydroRackWeeksTotalOf(rack), via3D.HydroRackWeeksTotalOf(rack));
            Assert.AreEqual(direct.GetStock(MainGameResourceId.Minerals), via3D.GetStock(MainGameResourceId.Minerals), "same cost as the old map");
            Assert.AreEqual(direct.HydroSignature(), via3D.HydroSignature(), "same saved ship-module state");
            Assert.AreEqual(StarshipModuleStage.HydroFitting, StarshipBayModules3D.StageOf(via3D, MainGameColony.HydroponicsKitBayIndex, out _));

            // Packed cargo: nothing changes.
            int before = via3D.GetStock(MainGameResourceId.Minerals);
            StringAssert.Contains("PACKED", MainGameShipView3D.ActivateBay(via3D, 12));
            Assert.AreEqual(before, via3D.GetStock(MainGameResourceId.Minerals));

            var lower = new GameObject("lower").transform;
            var upper = new GameObject("upper").transform;
            try
            {
                var made = StarshipBayModules3D.Build(lower, upper, via3D, 1f, MainGameColony.HydroponicsKitBayIndex);
                Assert.IsNotNull(made[MainGameColony.HydroponicsKitBayIndex]);
                StringAssert.Contains("HydroFitting", made[MainGameColony.HydroponicsKitBayIndex].name);
                Assert.Greater(made[MainGameColony.HydroponicsKitBayIndex].transform.childCount, 4, "scaffolding drawn");
                Assert.AreEqual(lower, made[MainGameColony.HydroponicsKitBayIndex].transform.parent.parent, "lower-deck bay under the lower root");
                Assert.AreEqual(lower, made[MainGameColony.CrewQuartersBayIndices[2]].transform.parent.parent, "t565u: every buildable Crew Quarters is downstairs under the lower root");
                Assert.IsNull(made[0], "the locked Bridge keeps its built-in cockpit");
                Assert.IsNotNull(made[12]);
                StringAssert.Contains("Crates", made[12].name);
                Assert.IsNotNull(lower.Find(StarshipBayModules3D.RootName + "/SelectedBayFrame"), "selected bay is framed");
                StarshipBayModules3D.Build(lower, upper, via3D, 1f, -1);
                Assert.AreEqual(1, CountNamed(lower, StarshipBayModules3D.RootName), "rebuild replaces, never stacks");
            }
            finally { Object.DestroyImmediate(lower.gameObject); Object.DestroyImmediate(upper.gameObject); }
        }

        [Test]
        public void InsideTheShip_OutdoorHudClutterHides_AndExitRestoresIt()
        {
            var hud = new GameObject("MainGameHUD_Canvas", typeof(RectTransform), typeof(Canvas));
            GameObject Child(string n) { var g = new GameObject(n, typeof(RectTransform)); g.transform.SetParent(hud.transform, false); return g; }
            var hint = Child("HintBar"); var stats = Child("ColonyStats"); var teach = Child("CameraTeach"); var banner = Child("Banner");
            var statsGroup = stats.AddComponent<CanvasGroup>(); statsGroup.alpha = 0.9f;
            MainGameShipView3D.TestBypass = true;
            Assert.IsTrue(MainGameShipView3D.TryOpen());
            Assert.AreEqual(0f, hint.GetComponent<CanvasGroup>().alpha, "DO THIS hint bar hidden inside the ship");
            Assert.IsFalse(hint.GetComponent<CanvasGroup>().blocksRaycasts);
            Assert.AreEqual(0f, statsGroup.alpha, "stats / guide panel hidden");
            Assert.AreEqual(0f, teach.GetComponent<CanvasGroup>().alpha);
            Assert.IsNull(banner.GetComponent<CanvasGroup>(), "resource banner stays");
            Assert.IsFalse(MainGameShipView3D.CardVisible, "no build card until a bay is picked");
            MainGameShipView3D.Close();
            Assert.IsNull(hint.GetComponent<CanvasGroup>(), "added groups removed on exit");
            Assert.AreEqual(0.9f, statsGroup.alpha, 1e-4f, "existing group restored exactly");
            Assert.IsTrue(statsGroup.blocksRaycasts);
            Assert.AreEqual(0, ShipHudDeclutter.HiddenCount);
        }

        [Test]
        public void BadgesAndPrompt_FollowLiveColonyState_AndBadgeClickSelectsAndBuilds()
        {
            var c = MainGameColony.CreateLanding(); c.StartMainGame();
            MainGameShipView3D.TestBypass = true;
            MainGameShipView3D.TestColony = c;
            var badges = MainGameShipView3D.BadgeBays(c);
            CollectionAssert.Contains(badges, MainGameColony.HydroponicsKitBayIndex, "first hydro kit is badged");
            CollectionAssert.DoesNotContain(badges, 0, "locked Bridge gets no badge");
            CollectionAssert.DoesNotContain(badges, 12, "packed cargo gets no badge");
            StringAssert.Contains("+ Hydroponics", StarshipBayActions.BadgeText(c, MainGameColony.HydroponicsKitBayIndex));
            StringAssert.Contains(MainGameData.HydroRackMineralCost + " Mat", StarshipBayActions.BadgeText(c, MainGameColony.HydroponicsKitBayIndex));
            StringAssert.Contains("(+FOOD)", StarshipBayActions.ButtonText(c, MainGameColony.HydroponicsKitBayIndex));
            Assert.IsTrue(StarshipBayActions.Affordable(c, MainGameColony.HydroponicsKitBayIndex), "landing stock covers the first rack");
            string prompt = StarshipBayActions.Prompt(c, out int target);
            StringAssert.Contains("Hydroponics", prompt);
            Assert.AreEqual(MainGameColony.HydroponicsKitBayIndex, target);

            Assert.IsTrue(MainGameShipView3D.TryOpen());
            StringAssert.Contains("Build Hydroponics for food", MainGameShipView3D.PromptLine);
            Assert.AreEqual(MainGameShipView3D.DeckView.LowerAndHold, MainGameShipView3D.View, "opens on the deck the prompt points at");
            MainGameShipView3D.SetView(MainGameShipView3D.DeckView.AllDecks);
            MainGameShipView3D.ClickPrompt(); // same as clicking the prompt or the badge
            Assert.AreEqual(MainGameColony.HydroponicsKitBayIndex, MainGameShipView3D.SelectedBay);
            Assert.AreEqual(MainGameShipView3D.DeckView.LowerAndHold, MainGameShipView3D.View, "a lower-deck bay switches the view so it's visible");
            Assert.IsTrue(MainGameShipView3D.CardVisible);
            int have = c.GetStock(MainGameResourceId.Minerals);
            StringAssert.Contains("FITTING", MainGameShipView3D.RunAction());
            Assert.AreEqual(have - MainGameData.HydroRackMineralCost, c.GetStock(MainGameResourceId.Minerals));
            CollectionAssert.DoesNotContain(MainGameShipView3D.BadgeBays(c), MainGameColony.HydroponicsKitBayIndex, "badge goes once the fit starts");
            MainGameShipView3D.Select(MainGameColony.CrewQuartersBayIndices[2]);
            Assert.AreEqual(MainGameShipView3D.DeckView.LowerAndHold, MainGameShipView3D.View, "t565u: a Crew Quarters bay stays on the lower deck and hold view");
            MainGameShipView3D.Select(1);
            Assert.AreEqual(MainGameShipView3D.DeckView.AllDecks, MainGameShipView3D.View, "an upper-deck bay brings the upper deck back");

            var lower = new GameObject("lower").transform; var upper = new GameObject("upper").transform;
            try
            {
                StarshipBayModules3D.Build(lower, upper, c, 1f, -1, 0);
                Assert.IsNotNull(lower.Find(StarshipBayModules3D.RootName + "/BuildPadReady"), "affordable kit glows on the floor");
                Assert.IsNotNull(upper.Find(StarshipBayModules3D.RootName + "/HoverBayFrame"), "hovered bay is outlined");
            }
            finally { Object.DestroyImmediate(lower.gameObject); Object.DestroyImmediate(upper.gameObject); }
        }

        static int CountNamed(Transform t, string n) { int k = 0; for (int i = 0; i < t.childCount; i++) if (t.GetChild(i).name == n) k++; return k; }
    }
}
