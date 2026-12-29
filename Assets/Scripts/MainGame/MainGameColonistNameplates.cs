using GameDevTV.RTS.UI;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Overhead colonist nameplates (Brian 2026-12-18): a compact navy pill above each visible colonist with the
    /// colonist's name on line 1 and what they are doing right now (ColonistActivityText) on line 2.
    /// Screen-space overlay projected from the colonist's head, so the text stays the same crisp size at every zoom
    /// and inside the Starship. Plates fade out when colonists get small on screen (zoomed way out), hidden colonists
    /// get none, the colonist under the mouse keeps only the hover tooltip, and overlapping plates stack upward.
    /// UI only: nothing in the sim is read except names/activities, nothing is changed.
    /// </summary>
    public sealed partial class MainGameColonistDots
    {
        internal readonly struct NameplateSource
        {
            public readonly int Id;
            public readonly Vector3 Feet;
            public readonly Vector3 Head;
            public readonly bool CueShown;
            public NameplateSource(int id, Vector3 feet, Vector3 head, bool cue)
            { Id = id; Feet = feet; Head = head; CueShown = cue; }
        }

        /// <summary>Visible colonists and their feet / top-of-head world points. Read-only.</summary>
        internal void CollectNameplateSources(List<NameplateSource> into)
        {
            into.Clear();
            if (dotsRoot == null || !dotsRoot.gameObject.activeInHierarchy) return;
            foreach (var d in dots.Values)
            {
                if (d.T == null || !d.T.gameObject.activeInHierarchy || !DotVisibleForHover(d)) continue;
                Vector3 feet = d.T.position;
                Vector3 up = Vector3.up;
                float h = 0.78f;
                if (d.Body != null)
                {
                    if (d.LieOverride) { h = 0.35f; }           // lying in a bed: keep the plate low over the body
                    else up = d.Body.up;
                }
                Vector3 head = (d.Body != null ? d.Body.position : feet) + up * h;
                bool cue = d.CueRoot != null && d.CueRoot.activeInHierarchy;
                into.Add(new NameplateSource(d.ColonistId, feet, head, cue));
            }
        }
    }

    public sealed class MainGameColonistNameplates : MonoBehaviour
    {
        static MainGameColonistNameplates instance;

        sealed class Plate
        {
            public RectTransform Rt;
            public CanvasGroup Group;
            public TextMeshProUGUI Name, Activity;
            public string NameShown, ActivityShown;
            public int Id;
        }

        readonly Dictionary<int, Plate> plates = new();
        readonly List<MainGameColonistDots.NameplateSource> sources = new(32);
        readonly List<int> stale = new(8);
        readonly List<Rect> placed = new(32);
        readonly List<int> order = new(32);
        readonly Dictionary<int, MainGameColonist> byId = new();
        Canvas canvas;
        RectTransform canvasRt;
        float nextRosterRefresh;

        // Fade band by colonist screen height (px at 1080p): fully hidden below Min, fully shown above Full.
        const float FadeMinPx = 20f;
        const float FadeFullPx = 34f;
        const float PlateW = 176f;
        const float PlateH = 40f;

        public static MainGameColonistNameplates EnsureExists()
        {
            if (!Application.isPlaying) return null;
            if (instance != null) return instance;
            var go = new GameObject("MainGameColonistNameplates");
            instance = go.AddComponent<MainGameColonistNameplates>();
            return instance;
        }

        void Awake()
        {
            if (instance == null) instance = this;
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        void BuildCanvas()
        {
            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 470; // behind the card hand (480), HUD (500) and every window, so tags never draw over panels (Brian 2026-12-23)
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasRt = canvasGo.GetComponent<RectTransform>();
        }

        Plate MakePlate(int id)
        {
            var go = new GameObject("Nameplate_" + id, typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            go.transform.SetParent(canvasRt, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(PlateW, PlateH);
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.04f, 0.08f, 0.20f, 0.80f); // dark navy, semi-transparent
            bg.raycastTarget = false;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 0.74f, 0.22f, 0.55f); // thin amber edge
            outline.effectDistance = new Vector2(1f, -1f);
            var group = go.GetComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            var name = MakeText(go.transform, "Name", 15f, Color.white, 20f, 19f);
            var act = MakeText(go.transform, "Activity", 13f, new Color(1f, 0.82f, 0.32f), 2f, 17f);
            return new Plate { Rt = rt, Group = group, Name = name, Activity = act, Id = id };
        }

        static TextMeshProUGUI MakeText(Transform parent, string n, float size, Color color, float yBottom, float h)
        {
            var go = new GameObject(n, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.fontSize = size;
            t.fontStyle = FontStyles.Bold;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.enableAutoSizing = true;
            t.fontSizeMin = size - 3f;
            t.fontSizeMax = size;
            t.raycastTarget = false;
            var rt = t.rectTransform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.offsetMin = new Vector2(5f, yBottom);
            rt.offsetMax = new Vector2(-5f, yBottom + h);
            return t;
        }

        static bool Blocked()
        {
            // HGW-407: colonist name plates are outdoor labels; keep them out of the Starship cutaway.
            return PauseMenuUI.IsOpen || MainMenuUI.IsOpen || MainGamePlanetMapUI.IsShowing
                || UI.MainGameShipView3D.IsOpen || UI.MainGameStarshipInteriorUI.IsOpen;
        }

        void HideAll()
        {
            foreach (var p in plates.Values)
                if (p.Rt != null && p.Rt.gameObject.activeSelf) p.Rt.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            var dots = MainGameColonistDots.Instance;
            var colony = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            var cam = Camera.main;
            if (dots == null || colony == null || cam == null || !MainGameController.IsActive || Blocked())
            {
                HideAll();
                return;
            }
            if (canvas == null) BuildCanvas();

            if (Time.unscaledTime >= nextRosterRefresh || byId.Count == 0)
            {
                nextRosterRefresh = Time.unscaledTime + 1f;
                byId.Clear();
                var roster = colony.Roster;
                for (int i = 0; i < roster.Count; i++) byId[roster[i].Id] = roster[i];
            }

            dots.CollectNameplateSources(sources);

            // The hovered colonist already gets the hover tooltip: don't double up on it.
            int hoveredId = -1;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            Vector2 mp = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            dots.TryGetHoveredColonist(mp, out hoveredId, out _, out _);

            float sf = canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
            float resScale = Screen.height / 1080f;
            float sw = Screen.width, sh = Screen.height;

            stale.Clear();
            foreach (var kv in plates) stale.Add(kv.Key);
            order.Clear();
            placed.Clear();

            // Candidates: on screen, big enough on screen, not hovered.
            for (int i = 0; i < sources.Count; i++)
            {
                var s = sources[i];
                if (s.Id == hoveredId) continue;
                if (MainGameSpectate.IsActive && s.Id == MainGameSpectate.ColonistId) continue;
                if (!byId.TryGetValue(s.Id, out var c) || c == null) continue;
                Vector3 hp = cam.WorldToScreenPoint(s.Head);
                if (hp.z <= 0f) continue;
                if (MainGameSpectate.FirstPersonEngaged)
                {
                    if (hp.z < 2.2f || hp.x < sw * 0.12f || hp.x > sw * 0.88f || hp.y < sh * 0.12f || hp.y > sh * 0.84f) continue;
                }
                else if (hp.x < -40f || hp.x > sw + 40f || hp.y < -40f || hp.y > sh + 40f) continue;
                Vector3 fp = cam.WorldToScreenPoint(s.Feet);
                float px = fp.z > 0f ? Vector2.Distance(new Vector2(fp.x, fp.y), new Vector2(hp.x, hp.y)) : 999f;
                float alpha = Mathf.InverseLerp(FadeMinPx * resScale, FadeFullPx * resScale, px);
                if (alpha <= 0.02f) continue;

                if (!plates.TryGetValue(s.Id, out var p) || p.Rt == null)
                {
                    p = MakePlate(s.Id);
                    plates[s.Id] = p;
                }
                stale.Remove(s.Id);

                string nm = c.Name ?? "";
                if (p.NameShown != nm) { p.NameShown = nm; p.Name.text = GameDevTV.RTS.UI.MainGameUiText.SanitizeForTmp(nm); }
                string act = colony.ColonistActivityText(c) ?? "";
                if (p.ActivityShown != act) { p.ActivityShown = act; p.Activity.text = GameDevTV.RTS.UI.MainGameUiText.SanitizeForTmp(act); }

                float lift = (s.CueShown ? 34f : 8f) * resScale; // clear a speech / status cue bubble
                Vector2 pos = new Vector2(hp.x, hp.y + lift) / sf;
                p.Rt.anchoredPosition = pos; // temporary; stacking below
                p.Group.alpha = alpha;
                if (!p.Rt.gameObject.activeSelf) p.Rt.gameObject.SetActive(true);
                order.Add(s.Id);
            }

            for (int i = 0; i < stale.Count; i++)
            {
                if (plates.TryGetValue(stale[i], out var p) && p.Rt != null && p.Rt.gameObject.activeSelf)
                    p.Rt.gameObject.SetActive(false);
            }

            // Stack overlapping plates upward, lowest on screen first.
            order.Sort((a, b) => plates[a].Rt.anchoredPosition.y.CompareTo(plates[b].Rt.anchoredPosition.y));
            float cw = canvasRt.rect.width, ch = canvasRt.rect.height;
            for (int i = 0; i < order.Count; i++)
            {
                var p = plates[order[i]];
                Vector2 pos = p.Rt.anchoredPosition;
                pos.x = Mathf.Clamp(pos.x, PlateW * 0.5f + 2f, cw - PlateW * 0.5f - 2f);
                for (int pass = 0; pass < 6; pass++)
                {
                    bool moved = false;
                    var r = new Rect(pos.x - PlateW * 0.5f, pos.y, PlateW, PlateH);
                    for (int j = 0; j < placed.Count; j++)
                    {
                        var q = placed[j];
                        if (r.xMax + 2f < q.xMin || r.xMin - 2f > q.xMax) continue;
                        if (r.yMax + 2f < q.yMin || r.yMin - 2f > q.yMax) continue;
                        pos.y = q.yMax + 3f;
                        moved = true;
                    }
                    if (!moved) break;
                }
                if (pos.y + PlateH > ch - 2f) pos.y = ch - 2f - PlateH;
                p.Rt.anchoredPosition = pos;
                placed.Add(new Rect(pos.x - PlateW * 0.5f, pos.y, PlateW, PlateH));
            }
        }
    }
}
