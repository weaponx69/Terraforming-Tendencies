using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>Small shared vertical scrollbar for runtime panels (GB-46: long reports and lists scroll with a visible bar).</summary>
    public static class MainGameUiScrollbar
    {
        public const float Width = 12f;

        /// <summary>
        /// Create a vertical scrollbar under <paramref name="parent"/>, anchored to the right edge with the given
        /// top and bottom insets, and wire it to <paramref name="scroll"/>. The bar hides itself when there is nothing to scroll.
        /// </summary>
        public static Scrollbar Add(Transform parent, ScrollRect scroll, float rightInset, float topInset, float bottomInset)
        {
            var go = new GameObject("Scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.offsetMin = new Vector2(-(rightInset + Width), bottomInset);
            rt.offsetMax = new Vector2(-rightInset, -topInset);
            var bg = go.GetComponent<Image>();
            bg.color = new Color(1f, 1f, 1f, 0.18f);
            var sb = go.GetComponent<Scrollbar>();
            sb.direction = Scrollbar.Direction.BottomToTop;
            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(go.transform, false);
            var handleImg = handleGo.GetComponent<Image>();
            handleImg.color = new Color(0.4f, 0.65f, 0.85f, 0.95f);
            var handleRt = (RectTransform)handleGo.transform;
            handleRt.anchorMin = Vector2.zero;
            handleRt.anchorMax = Vector2.one;
            handleRt.offsetMin = new Vector2(2f, 2f);
            handleRt.offsetMax = new Vector2(-2f, -2f);
            sb.handleRect = handleRt;
            sb.targetGraphic = handleImg;
            if (scroll != null)
            {
                scroll.verticalScrollbar = sb;
                scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
                scroll.verticalScrollbarSpacing = 0f;
            }
            return sb;
        }
    }
}
