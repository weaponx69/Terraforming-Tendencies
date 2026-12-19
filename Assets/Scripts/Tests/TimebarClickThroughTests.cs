using System.Collections.Generic;
using GameDevTV.RTS.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GameDevTV.RTS.Tests
{
    /// <summary>Clicking the bottom timebar (or any HUD overlay) must not fall through to the 3D world / Starship Enter Ship.</summary>
    public class TimebarClickThroughTests
    {
        readonly List<GameObject> spawned = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in spawned) if (go != null) Object.DestroyImmediate(go);
            spawned.Clear();
        }

        GameObject Make(string name, Transform parent = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            if (parent != null) go.transform.SetParent(parent, false);
            else spawned.Add(go);
            return go;
        }

        static RaycastResult Hit(GameObject go) => new RaycastResult { gameObject = go };

        [Test]
        public void TimelineStripBackground_IsRaycastTarget_AndScrubSurface()
        {
            var hudRoot = Make("Root");
            var ui = MainGameTimelineUI.Build(hudRoot.transform);
            var chrome = ui.GetComponent<Image>();
            Assert.IsNotNull(chrome);
            Assert.IsTrue(chrome.raycastTarget, "the strip background must catch pointer hits");
            Assert.IsNotNull(ui.GetComponent<EventTrigger>(), "holding on the strip background runs time like the rows");
            foreach (var rowName in new[] { "WeekRow", "JobRow" })
            {
                var row = ui.transform.Find(rowName);
                Assert.IsNotNull(row, rowName);
                Assert.IsTrue(row.GetComponent<Image>().raycastTarget, rowName + " raycast");
            }
        }

        [Test]
        public void PointerHitsHudOverlay_TimelineRowsAndBackground_BlockWorldClick()
        {
            var canvasGo = Make(UiPlaythroughUtil.MainGameHudCanvasName);
            canvasGo.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var root = Make("Root", canvasGo.transform);
            var ui = MainGameTimelineUI.Build(root.transform);

            Assert.IsTrue(UiPlaythroughUtil.PointerHitsHudOverlay(new List<RaycastResult> { Hit(ui.gameObject) }),
                "strip background");
            Assert.IsTrue(UiPlaythroughUtil.PointerHitsHudOverlay(new List<RaycastResult> { Hit(ui.transform.Find("WeekRow").gameObject) }),
                "week row scrub bar");
            Assert.IsTrue(UiPlaythroughUtil.PointerHitsHudOverlay(new List<RaycastResult> { Hit(ui.transform.Find("JobRow").gameObject) }),
                "job row scrub bar");
        }

        [Test]
        public void PointerHitsHudOverlay_IgnoresNonRaycastAndOtherCanvases()
        {
            var canvasGo = Make(UiPlaythroughUtil.MainGameHudCanvasName);
            canvasGo.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var deco = Make("Banner", canvasGo.transform);
            var decoImg = deco.AddComponent<Image>();
            decoImg.raycastTarget = false;
            Assert.IsFalse(UiPlaythroughUtil.PointerHitsHudOverlay(new List<RaycastResult> { Hit(deco) }));

            var other = Make("SomeOtherCanvas");
            other.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var panel = Make("Panel", other.transform);
            panel.AddComponent<Image>().raycastTarget = true;
            Assert.IsFalse(UiPlaythroughUtil.PointerHitsHudOverlay(new List<RaycastResult> { Hit(panel) }));

            var world = Make("StarshipHull");
            Assert.IsFalse(UiPlaythroughUtil.PointerHitsHudOverlay(new List<RaycastResult> { Hit(world) }));
            Assert.IsFalse(UiPlaythroughUtil.PointerHitsHudOverlay(null));
        }
    }
}
