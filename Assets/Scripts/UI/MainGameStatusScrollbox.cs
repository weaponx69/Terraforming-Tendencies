using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// Left status feed as a dismissible scrollbox (Brian 2026-12-18 "Lets fix everything").
    /// Every corner note (MainGameHUD.ShowNote / PrependNote) becomes one entry, newest at the top, and stays
    /// until the player dismisses it (x), so updates no longer vanish after 8 seconds or stack into one block.
    /// Header: STATUS title, Clear (removes every entry) and Hide / Show (collapses to the header; new entries
    /// while collapsed raise an unread badge). Mouse wheel and the scrollbar scroll the list.
    /// The box sits above the yellow hint bar and is capped so it stays clear of the top banner.
    /// </summary>
    public class MainGameStatusScrollbox : MonoBehaviour
    {
        public const int MaxEntries = 48;
        const float BoxWidth = 520f;
        const float HeaderHeight = 36f;
        const float CollapsedWidth = 200f; // declutter pass: compact "Status (N)" pill while collapsed
        const float Pad = 6f;
        const float MaxListHeight = 236f;
        const float MinListHeight = 44f;
        const float RowGap = 4f;
        const float RowPadV = 6f;
        const float DismissSize = 26f;
        const float ScrollbarReserve = 16f;

        static readonly Color Navy = new Color(0.03f, 0.06f, 0.11f, 0.92f);
        static readonly Color NavyHeader = new Color(0.07f, 0.13f, 0.24f, 0.98f);
        static readonly Color RowBg = new Color(0.08f, 0.13f, 0.22f, 0.85f);
        static readonly Color RowBgNew = new Color(0.11f, 0.19f, 0.31f, 0.92f);
        static readonly Color Amber = new Color(1f, 0.78f, 0.36f, 1f);
        static readonly Color ButtonBlue = new Color(0.12f, 0.42f, 0.62f, 0.98f);
        static readonly Color DismissRed = new Color(0.45f, 0.16f, 0.18f, 0.95f);

        sealed class Entry
        {
            public string Text;
            public RectTransform Row;
            public Image Bg;
            public TextMeshProUGUI Label;
            public float AddedAt;
            public int FocusTile = -1; // repair sign-off: click-to-focus target
        }

        readonly List<Entry> entries = new List<Entry>();
        RectTransform root;
        RectTransform header;
        RectTransform scrollGo;
        RectTransform viewport;
        RectTransform content;
        ScrollRect scroll;
        TextMeshProUGUI title;
        TextMeshProUGUI badgeText;
        GameObject badge;
        TextMeshProUGUI collapseLabel;
        GameObject clearButton;
        Button headerButton;
        // Declutter pass (Brian 2026-12-21: "the screen is getting busy again"): start collapsed to a compact pill.
        bool collapsed = true;
        int unread;
        float bottomY;
        float leftX;
        float maxBoxHeight = 320f;
        bool layoutDirty = true;

        /// <summary>Box is on screen (expanded or collapsed to its header).</summary>
        public bool IsShown => root != null && root.gameObject.activeInHierarchy;

        /// <summary>Height the box takes on screen right now (0 when hidden), for stacking other left-side boxes above it.</summary>
        public float ShownHeight => IsShown ? root.sizeDelta.y : 0f;

        public RectTransform BoxRect => root;

        public int EntryCount => entries.Count;

        public static MainGameStatusScrollbox Build(Transform parent, float leftX, float bottomY)
        {
            var go = new GameObject("StatusScrollbox", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var box = go.AddComponent<MainGameStatusScrollbox>();
            box.leftX = leftX;
            box.bottomY = bottomY;
            box.BuildUi();
            return box;
        }

        void BuildUi()
        {
            root = (RectTransform)transform;
            root.anchorMin = root.anchorMax = new Vector2(0f, 0f);
            root.pivot = new Vector2(0f, 0f);
            root.anchoredPosition = new Vector2(leftX, bottomY);
            root.sizeDelta = new Vector2(BoxWidth, HeaderHeight + MaxListHeight);
            var bg = gameObject.AddComponent<Image>();
            bg.color = Navy;
            bg.raycastTarget = true; // catches the wheel so it scrolls the list instead of zooming the camera

            // Header bar.
            var headerGo = new GameObject("Header", typeof(RectTransform), typeof(Image));
            headerGo.transform.SetParent(root, false);
            header = (RectTransform)headerGo.transform;
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = new Vector2(1f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.offsetMin = new Vector2(0f, -HeaderHeight);
            header.offsetMax = Vector2.zero;
            headerGo.GetComponent<Image>().color = NavyHeader;

            title = MakeText(header, "Title", "STATUS", 18f, TextAlignmentOptions.MidlineLeft, Amber, true);
            var trt = title.rectTransform;
            trt.anchorMin = new Vector2(0f, 0f);
            trt.anchorMax = new Vector2(0f, 1f);
            trt.pivot = new Vector2(0f, 0.5f);
            trt.anchoredPosition = new Vector2(12f, 0f);
            trt.sizeDelta = new Vector2(110f, 0f);

            // Unread badge (only while collapsed).
            badge = new GameObject("UnreadBadge", typeof(RectTransform), typeof(Image));
            badge.transform.SetParent(header, false);
            var brt = (RectTransform)badge.transform;
            brt.anchorMin = brt.anchorMax = new Vector2(0f, 0.5f);
            brt.pivot = new Vector2(0f, 0.5f);
            brt.anchoredPosition = new Vector2(112f, 0f);
            brt.sizeDelta = new Vector2(40f, 24f);
            badge.GetComponent<Image>().color = new Color(0.85f, 0.45f, 0.12f, 1f);
            badge.GetComponent<Image>().raycastTarget = false;
            badgeText = MakeText(brt, "Count", "", 16f, TextAlignmentOptions.Center, Color.white, true);
            Stretch(badgeText.rectTransform);
            badge.SetActive(false);

            var collapseBtn = MakeButton(header, "Hide", new Vector2(-6f, 0f), new Vector2(84f, 28f), ButtonBlue, ToggleCollapsed);
            collapseLabel = collapseBtn.GetComponentInChildren<TextMeshProUGUI>();
            clearButton = MakeButton(header, "Clear", new Vector2(-96f, 0f), new Vector2(76f, 28f), ButtonBlue, Clear).gameObject;

            // Collapsed pill: clicking anywhere on the header expands the log.
            headerButton = headerGo.AddComponent<Button>();
            headerButton.targetGraphic = headerGo.GetComponent<Image>();
            headerButton.onClick.AddListener(() => { if (collapsed) ToggleCollapsed(); });
            RefreshHeader();

            // Scroll area.
            var sgo = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
            sgo.transform.SetParent(root, false);
            scrollGo = (RectTransform)sgo.transform;
            scrollGo.anchorMin = Vector2.zero;
            scrollGo.anchorMax = Vector2.one;
            scrollGo.offsetMin = new Vector2(Pad, Pad);
            scrollGo.offsetMax = new Vector2(-Pad, -(HeaderHeight + 2f));
            scroll = sgo.GetComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;
            scroll.inertia = true;

            var vgo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
            vgo.transform.SetParent(scrollGo, false);
            viewport = (RectTransform)vgo.transform;
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = viewport.offsetMax = Vector2.zero;
            var vhit = vgo.GetComponent<Image>();
            vhit.color = new Color(0f, 0f, 0f, 0f);
            vhit.raycastTarget = true;
            scroll.viewport = viewport;

            var cgo = new GameObject("Content", typeof(RectTransform));
            cgo.transform.SetParent(viewport, false);
            content = (RectTransform)cgo.transform;
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            scroll.content = content;

            MainGameUiScrollbar.Add(scrollGo, scroll, 0f, 0f, 0f);

            gameObject.SetActive(false);
        }

        // Brian t1560u: the STATUS box is tucked into the Details drawer instead of sitting on the left HUD.
        bool docked;
        float dockWidth = 280f;
        float dockBottomInset = 6f, dockHeight = 230f;

        /// <summary>Move the status box into the Details drawer (bottom part) and keep it expanded there.</summary>
        public void DockInto(Transform parent, float bottomInset, float height)
        {
            if (root == null || parent == null) return;
            docked = true;
            collapsed = false;
            unread = 0;
            root.SetParent(parent, false);
            root.anchorMin = new Vector2(0f, 0f);
            root.anchorMax = new Vector2(1f, 0f);
            root.pivot = new Vector2(0.5f, 0f);
            root.offsetMin = new Vector2(8f, bottomInset);
            root.offsetMax = new Vector2(-8f, bottomInset + height);
            dockBottomInset = bottomInset;
            dockHeight = height;
            if (collapseLabel != null) collapseLabel.transform.parent.gameObject.SetActive(false);
            if (headerButton != null) headerButton.enabled = false;
            gameObject.SetActive(true);
            RefreshHeader();
            layoutDirty = true;
        }

        /// <summary>2026-12-19 UI fix: move the box sideways (right of the Mission Control comms panel while it is open).</summary>
        public void SetLeft(float x)
        {
            if (docked) return; // stays docked in the Details drawer
            if (root == null || Mathf.Approximately(x, leftX)) return;
            leftX = x;
            root.anchoredPosition = new Vector2(leftX, bottomY);
        }

        /// <summary>Keep the box inside the play area: never above <paramref name="topLimitY"/> (canvas units from the bottom).</summary>
        public void SetBounds(float bottom, float topLimitY)
        {
            if (docked) return; // stays docked in the Details drawer
            bottomY = bottom;
            float avail = topLimitY - bottom;
            float cap = Mathf.Clamp(avail, HeaderHeight + MinListHeight, HeaderHeight + MaxListHeight + Pad * 2f);
            if (!Mathf.Approximately(cap, maxBoxHeight) || !Mathf.Approximately(root.anchoredPosition.y, bottom))
            {
                maxBoxHeight = cap;
                root.anchoredPosition = new Vector2(leftX, bottomY);
                layoutDirty = true;
            }
        }

        /// <summary>Add one status entry at the top (newest first).</summary>
        public void Push(string text)
        {
            if (root == null || string.IsNullOrWhiteSpace(text)) return;
            string clean = MainGameUiText.SanitizeForTmp(text.Trim());
            if (string.IsNullOrEmpty(clean)) return;
            // Same message again while it is still the newest entry: don't stack copies, just refresh it.
            if (entries.Count > 0 && entries[0].Text == clean)
            {
                entries[0].AddedAt = Time.unscaledTime;
                if (collapsed) { unread = Mathf.Max(unread, 1); RefreshHeader(); }
                if (!docked && !root.gameObject.activeSelf) root.gameObject.SetActive(true); // docked: the Details drawer controls visibility
                return;
            }

            var e = new Entry { Text = clean, AddedAt = Time.unscaledTime };
            BuildRow(e);
            entries.Insert(0, e);
            e.Row.SetSiblingIndex(0);
            while (entries.Count > MaxEntries)
            {
                var old = entries[entries.Count - 1];
                entries.RemoveAt(entries.Count - 1);
                if (old.Row != null) Destroy(old.Row.gameObject);
            }
            if (collapsed) unread++;
            if (!docked && !root.gameObject.activeSelf) root.gameObject.SetActive(true); // docked: the Details drawer controls visibility
            layoutDirty = true;
            RefreshHeader();
            if (scroll != null) scroll.verticalNormalizedPosition = 1f;
        }

        /// <summary>Repair sign-off: add an entry whose row, when clicked, flies the camera to <paramref name="tile"/>.</summary>
        public void PushForTile(string text, int tile)
        {
            int before = entries.Count;
            string newestBefore = before > 0 ? entries[0].Text : null;
            Push(text);
            if (entries.Count > 0 && (entries.Count != before || entries[0].Text != newestBefore))
            {
                var e = entries[0];
                e.FocusTile = tile;
                if (e.Row != null && e.Row.GetComponent<Button>() == null)
                {
                    var b = e.Row.gameObject.AddComponent<Button>();
                    b.targetGraphic = e.Bg;
                    var captured = e;
                    b.onClick.AddListener(() =>
                    {
                        if (captured.FocusTile >= 0)
                            GameDevTV.RTS.MainGame.MainGameOfflineMarker.FocusTile(captured.FocusTile);
                    });
                }
            }
        }

        void BuildRow(Entry e)
        {
            var rowGo = new GameObject("StatusEntry", typeof(RectTransform), typeof(Image));
            rowGo.transform.SetParent(content, false);
            e.Row = (RectTransform)rowGo.transform;
            e.Row.anchorMin = new Vector2(0f, 1f);
            e.Row.anchorMax = new Vector2(1f, 1f);
            e.Row.pivot = new Vector2(0.5f, 1f);
            e.Bg = rowGo.GetComponent<Image>();
            e.Bg.color = RowBgNew;
            e.Bg.raycastTarget = true;

            e.Label = MakeText(e.Row, "Text", e.Text, 19f, TextAlignmentOptions.TopLeft, Color.white, false);
            e.Label.textWrappingMode = TextWrappingModes.Normal;
            e.Label.overflowMode = TextOverflowModes.Overflow;
            var lrt = e.Label.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(10f, RowPadV);
            lrt.offsetMax = new Vector2(-(DismissSize + 10f + ScrollbarReserve), -RowPadV);

            var x = MakeButton(e.Row, "x", new Vector2(-(6f + ScrollbarReserve), 0f), new Vector2(DismissSize, DismissSize), DismissRed, null);
            var xrt = (RectTransform)x.transform;
            xrt.anchorMin = xrt.anchorMax = new Vector2(1f, 1f);
            xrt.pivot = new Vector2(1f, 1f);
            xrt.anchoredPosition = new Vector2(-(4f + ScrollbarReserve), -4f);
            var captured = e;
            x.onClick.AddListener(() => Dismiss(captured));
        }

        void Dismiss(Entry e)
        {
            if (e == null || !entries.Remove(e)) return;
            if (e.Row != null) Destroy(e.Row.gameObject);
            layoutDirty = true;
            if (entries.Count == 0) HideBox();
            RefreshHeader();
        }

        /// <summary>Remove every entry and hide the box (it comes back with the next status update).</summary>
        public void Clear()
        {
            foreach (var e in entries)
                if (e.Row != null) Destroy(e.Row.gameObject);
            entries.Clear();
            HideBox();
        }

        void HideBox()
        {
            unread = 0;
            if (root != null) root.gameObject.SetActive(false);
        }

        public void ToggleCollapsed()
        {
            if (docked) return;
            collapsed = !collapsed;
            if (!collapsed) unread = 0;
            layoutDirty = true;
            RefreshHeader();
        }

        void RefreshHeader()
        {
            if (collapseLabel != null) collapseLabel.text = collapsed ? "Show" : "Hide";
            if (title != null) title.text = entries.Count > 0
                ? (collapsed ? $"Status ({entries.Count})" : $"STATUS ({entries.Count})")
                : "STATUS";
            if (clearButton != null && clearButton.activeSelf == collapsed) clearButton.SetActive(!collapsed);
            if (collapseLabel != null && collapseLabel.transform.parent.gameObject.activeSelf == collapsed)
                collapseLabel.transform.parent.gameObject.SetActive(!collapsed);
            if (headerButton != null) headerButton.enabled = collapsed;
            if (title != null) title.rectTransform.sizeDelta = new Vector2(collapsed ? 120f : 110f, 0f);
            bool showBadge = collapsed && unread > 0;
            if (badge != null && badge.activeSelf != showBadge) badge.SetActive(showBadge);
            if (showBadge && badgeText != null) badgeText.text = unread > 99 ? "99+" : unread.ToString();
        }

        void LateUpdate()
        {
            if (root == null || !root.gameObject.activeSelf) return;
            if (layoutDirty)
            {
                layoutDirty = false;
                Relayout();
            }
            // Newest rows fade from highlight to the normal row colour over a few seconds.
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e.Bg == null) continue;
                float t = Mathf.Clamp01((Time.unscaledTime - e.AddedAt) / 4f);
                e.Bg.color = Color.Lerp(RowBgNew, RowBg, t);
            }
        }

        float TextWidth => (docked ? dockWidth : BoxWidth) - Pad * 2f - 10f - (DismissSize + 10f + ScrollbarReserve);

        void Relayout()
        {
            scrollGo.gameObject.SetActive(!collapsed);
            if (collapsed)
            {
                root.sizeDelta = new Vector2(CollapsedWidth, HeaderHeight);
                return;
            }
            if (docked && root.rect.width > 1f) dockWidth = root.rect.width;
            float y = 0f;
            float w = TextWidth;
            foreach (var e in entries)
            {
                if (e.Row == null) continue;
                Vector2 pref = e.Label.GetPreferredValues(e.Text, w, 0f);
                float h = Mathf.Max(DismissSize + 8f, pref.y + RowPadV * 2f);
                e.Row.sizeDelta = new Vector2(0f, h);
                e.Row.anchoredPosition = new Vector2(0f, -y);
                y += h + RowGap;
            }
            if (entries.Count > 0) y -= RowGap;
            content.sizeDelta = new Vector2(0f, y);
            float maxList = Mathf.Max(MinListHeight, maxBoxHeight - HeaderHeight - Pad - 2f);
            float list = Mathf.Clamp(y, MinListHeight, maxList);
            root.sizeDelta = new Vector2(BoxWidth, HeaderHeight + 2f + list + Pad);
            // Docked: keep the fixed size DockInto gave it inside the Details drawer (sizeDelta would widen the stretched box).
            if (docked)
            {
                root.offsetMin = new Vector2(8f, dockBottomInset);
                root.offsetMax = new Vector2(-8f, dockBottomInset + dockHeight);
            }
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        static TextMeshProUGUI MakeText(Transform parent, string name, string text, float size,
            TextAlignmentOptions align, Color color, bool bold)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = align;
            tmp.color = color;
            tmp.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            tmp.raycastTarget = false;
            return tmp;
        }

        /// <summary>Header button anchored to the right edge of the header, vertically centred.</summary>
        static Button MakeButton(Transform parent, string label, Vector2 pos, Vector2 size, Color color,
            UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(label + "Button", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            go.GetComponent<Image>().color = color;
            var btn = go.GetComponent<Button>();
            if (onClick != null) btn.onClick.AddListener(onClick);
            var t = MakeText(go.transform, "Label", label, 16f, TextAlignmentOptions.Center, Color.white, true);
            Stretch(t.rectTransform);
            return btn;
        }
    }
}

