using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// HGW-387 — Per-Site Age Problems presentation.
    /// - Planet Map: high-contrast alert badge on every site with an active Age problem, naming the problem,
    ///   plus a clickable "Go to [Site]" jump button that switches straight to that site.
    /// - HUD: top-center crisis-style alert banner (same spot/style as the Cross-Site Crisis Alert Banner) with
    ///   "Go to [Site]" whenever another site has an active Age problem.
    /// - On site: panel naming the active Age problem with resolution guidance and a "Resolve On Site" button.
    /// - Guide: exposes the Planet Map button / jump button so MainGameGuideSpotlight can pulse and call out.
    /// </summary>
    public sealed class MainGameSiteAgeProblemUI : MonoBehaviour
    {
        static MainGameSiteAgeProblemUI instance;
        public static MainGameSiteAgeProblemUI Instance => instance;

        Canvas canvas;
        RectTransform banner;
        TextMeshProUGUI bannerTitle, bannerSub, bannerGoLabel;
        int bannerSite = -1;

        RectTransform onsite;
        TextMeshProUGUI onsiteTitle, onsiteBody, onsiteResult;
        int onsiteSite = -1;

        readonly List<RectTransform> badges = new();
        readonly List<TextMeshProUGUI> badgeTexts = new();
        readonly List<Button> jumpButtons = new();
        readonly List<TextMeshProUGUI> jumpLabels = new();
        readonly List<int> jumpTargets = new();
        RectTransform alertStrip;
        GameObject mapPanelSeen;
        float nextTick;

        static readonly Color Navy = new(0.035f, 0.07f, 0.16f, 0.97f);
        static readonly Color AlertRed = new(0.86f, 0.16f, 0.12f, 1f);
        static readonly Color Amber = new(1f, 0.78f, 0.25f, 1f);
        static readonly Color GoGreen = new(0.12f, 0.55f, 0.32f, 1f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("MainGameSiteAgeProblemUI");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MainGameSiteAgeProblemUI>();
        }

        static MainGameColony Colony => MainGameController.IsActive ? MainGameController.Instance?.Colony : null;

        void Awake()
        {
            instance = this;
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 1360; // just above the Planet Map (1350), below the guide spotlight (6100)
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();
            BuildBanner();
            BuildOnsite();
        }

        void OnDestroy() { if (instance == this) instance = null; }

        static TextMeshProUGUI MakeText(Transform parent, string name, float size, FontStyles style, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (TMP_Settings.defaultFontAsset != null) t.font = TMP_Settings.defaultFontAsset;
            t.fontSize = size;
            t.fontStyle = style;
            t.alignment = align;
            t.raycastTarget = false;
            t.color = Color.white;
            return t;
        }

        static void Stretch(RectTransform rt, Vector2 min, Vector2 max)
        {
            rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        }

        static Button MakeButton(Transform parent, string name, string text, Color col, UnityEngine.Events.UnityAction click, out TextMeshProUGUI label)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = col;
            var b = go.GetComponent<Button>();
            b.onClick.AddListener(click);
            label = MakeText(go.transform, "Label", 18f, FontStyles.Bold, TextAlignmentOptions.Center);
            Stretch(label.rectTransform, Vector2.zero, Vector2.one);
            label.enableAutoSizing = true; label.fontSizeMin = 11f; label.fontSizeMax = 18f;
            label.text = text;
            return b;
        }

        // ── HUD alert banner (top-center, same place as the Cross-Site Crisis Alert Banner) ──
        void BuildBanner()
        {
            var go = new GameObject("SiteAgeProblemBanner", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(transform, false);
            banner = (RectTransform)go.transform;
            banner.anchorMin = banner.anchorMax = new Vector2(0.5f, 1f);
            banner.pivot = new Vector2(0.5f, 1f);
            banner.sizeDelta = new Vector2(760f, 58f);
            banner.anchoredPosition = new Vector2(0f, -112f);
            go.GetComponent<Image>().color = Navy;
            var ol = go.AddComponent<Outline>();
            ol.effectColor = AlertRed; ol.effectDistance = new Vector2(2.5f, -2.5f);
            var accent = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            accent.transform.SetParent(go.transform, false);
            var art = (RectTransform)accent.transform;
            art.anchorMin = new Vector2(0f, 0f); art.anchorMax = new Vector2(0f, 1f); art.pivot = new Vector2(0f, 0.5f);
            art.sizeDelta = new Vector2(8f, 0f); art.anchoredPosition = Vector2.zero;
            accent.GetComponent<Image>().color = AlertRed;
            accent.GetComponent<Image>().raycastTarget = false;

            bannerTitle = MakeText(go.transform, "Title", 17f, FontStyles.Bold, TextAlignmentOptions.Left);
            bannerTitle.color = new Color(1f, 0.45f, 0.38f, 1f);
            var trt = bannerTitle.rectTransform;
            trt.anchorMin = new Vector2(0f, 0.5f); trt.anchorMax = new Vector2(1f, 1f);
            trt.offsetMin = new Vector2(20f, 0f); trt.offsetMax = new Vector2(-250f, -3f);
            bannerTitle.enableAutoSizing = true; bannerTitle.fontSizeMin = 11f; bannerTitle.fontSizeMax = 17f;

            bannerSub = MakeText(go.transform, "Sub", 14f, FontStyles.Normal, TextAlignmentOptions.Left);
            bannerSub.color = new Color(0.9f, 0.93f, 1f, 1f);
            var srt = bannerSub.rectTransform;
            srt.anchorMin = new Vector2(0f, 0f); srt.anchorMax = new Vector2(1f, 0.5f);
            srt.offsetMin = new Vector2(20f, 4f); srt.offsetMax = new Vector2(-250f, 0f);
            bannerSub.enableAutoSizing = true; bannerSub.fontSizeMin = 10f; bannerSub.fontSizeMax = 14f;

            var b = MakeButton(go.transform, "Banner Go To Site", "GO TO SITE", GoGreen, OnBannerGo, out bannerGoLabel);
            var brt = (RectTransform)b.transform;
            brt.anchorMin = brt.anchorMax = new Vector2(1f, 0.5f); brt.pivot = new Vector2(1f, 0.5f);
            brt.sizeDelta = new Vector2(226f, 42f); brt.anchoredPosition = new Vector2(-10f, 0f);
            go.SetActive(false);
        }

        void OnBannerGo()
        {
            if (bannerSite >= 0) JumpToSite(bannerSite);
        }

        /// <summary>Switch the active site straight to the target site (same path as the Planet Map "Go to this camp").</summary>
        public static bool JumpToSite(int site)
        {
            var ctrl = MainGameController.Instance;
            var c = Colony;
            if (ctrl == null || c == null) return false;
            if (site == c.ActiveCampIndex)
            {
                if (MainGamePlanetMapUI.IsShowing) MainGamePlanetMapUI.Instance?.Close();
                return true;
            }
            if (ctrl.SwitchToCamp(site, out string why))
            {
                if (MainGamePlanetMapUI.IsShowing) MainGamePlanetMapUI.Instance?.Close();
                return true;
            }
            MainGameHUD.Instance?.PrependNote(why);
            return false;
        }

        // ── On-site problem panel ──
        void BuildOnsite()
        {
            var go = new GameObject("SiteAgeProblemOnsitePanel", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(transform, false);
            onsite = (RectTransform)go.transform;
            onsite.anchorMin = onsite.anchorMax = new Vector2(0f, 1f);
            onsite.pivot = new Vector2(0f, 1f);
            onsite.sizeDelta = new Vector2(430f, 214f);
            onsite.anchoredPosition = new Vector2(16f, -150f);
            go.GetComponent<Image>().color = Navy;
            var ol = go.AddComponent<Outline>();
            ol.effectColor = Amber; ol.effectDistance = new Vector2(2.5f, -2.5f);

            onsiteTitle = MakeText(go.transform, "Title", 19f, FontStyles.Bold, TextAlignmentOptions.Left);
            onsiteTitle.color = Amber;
            var trt = onsiteTitle.rectTransform;
            trt.anchorMin = new Vector2(0f, 1f); trt.anchorMax = new Vector2(1f, 1f); trt.pivot = new Vector2(0.5f, 1f);
            trt.offsetMin = new Vector2(14f, -58f); trt.offsetMax = new Vector2(-14f, -8f);
            onsiteTitle.textWrappingMode = TextWrappingModes.Normal;
            onsiteTitle.enableAutoSizing = true; onsiteTitle.fontSizeMin = 12f; onsiteTitle.fontSizeMax = 19f;

            onsiteBody = MakeText(go.transform, "Body", 15f, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            var brt = onsiteBody.rectTransform;
            brt.anchorMin = new Vector2(0f, 0f); brt.anchorMax = new Vector2(1f, 1f);
            brt.offsetMin = new Vector2(14f, 62f); brt.offsetMax = new Vector2(-14f, -60f);
            onsiteBody.textWrappingMode = TextWrappingModes.Normal;
            onsiteBody.enableAutoSizing = true; onsiteBody.fontSizeMin = 10f; onsiteBody.fontSizeMax = 15f;

            var b = MakeButton(go.transform, "Resolve On Site Button", "RESOLVE ON SITE", GoGreen, OnResolveClicked, out var lbl);
            var rrt = (RectTransform)b.transform;
            rrt.anchorMin = new Vector2(0f, 0f); rrt.anchorMax = new Vector2(0f, 0f); rrt.pivot = new Vector2(0f, 0f);
            rrt.sizeDelta = new Vector2(220f, 44f); rrt.anchoredPosition = new Vector2(14f, 10f);

            onsiteResult = MakeText(go.transform, "Result", 13f, FontStyles.Italic, TextAlignmentOptions.Left);
            var ort = onsiteResult.rectTransform;
            ort.anchorMin = new Vector2(0f, 0f); ort.anchorMax = new Vector2(1f, 0f); ort.pivot = new Vector2(0f, 0f);
            ort.offsetMin = new Vector2(244f, 10f); ort.offsetMax = new Vector2(-10f, 54f);
            onsiteResult.textWrappingMode = TextWrappingModes.Normal;
            go.SetActive(false);
        }

        void OnResolveClicked()
        {
            var c = Colony;
            if (c == null) return;
            c.TryResolveSiteAgeProblem(c.ActiveCampIndex, out string msg);
            if (onsiteResult != null) onsiteResult.text = MainGameUiText.SanitizeForTmp(msg);
            MainGameHUD.Instance?.Refresh(c);
            Refresh();
        }

        /// <summary>Debug/verification: same as clicking "Resolve On Site".</summary>
        public static void DebugResolveOnSite() => instance?.OnResolveClicked();

        // ── Planet Map badges + jump buttons ──
        readonly List<Vector4> tileMargins = new();

        static TextMeshProUGUI TileLabel(RectTransform tile)
        {
            if (tile == null) return null;
            var t = tile.Find("Text");
            return t != null ? t.GetComponent<TextMeshProUGUI>() : tile.GetComponentInChildren<TextMeshProUGUI>();
        }

        void EnsureMapWidgets(MainGameColony c)
        {
            var map = MainGamePlanetMapUI.Instance;
            if (map == null) return;
            var tile0 = map.GuideSectorTile(0);
            if (tile0 == null) return;
            if (mapPanelSeen == tile0.gameObject && badges.Count == c.PlanetSectors.Count) return;
            foreach (var b in badges) if (b != null) Destroy(b.gameObject);
            foreach (var b in jumpButtons) if (b != null) Destroy(b.gameObject);
            if (alertStrip != null) Destroy(alertStrip.gameObject);
            badges.Clear(); badgeTexts.Clear(); jumpButtons.Clear(); jumpLabels.Clear(); jumpTargets.Clear(); tileMargins.Clear();
            mapPanelSeen = tile0.gameObject;

            for (int i = 0; i < c.PlanetSectors.Count; i++)
            {
                var tile = map.GuideSectorTile(i);
                var lbl0 = TileLabel(tile);
                tileMargins.Add(lbl0 != null ? lbl0.margin : Vector4.zero);

                // Badge across the top of the site tile, naming the problem.
                var badge = new GameObject("Site Age Problem Badge " + i, typeof(RectTransform), typeof(Image));
                badge.transform.SetParent(tile, false);
                var brt = (RectTransform)badge.transform;
                brt.anchorMin = new Vector2(0f, 1f); brt.anchorMax = new Vector2(1f, 1f); brt.pivot = new Vector2(0.5f, 1f);
                brt.offsetMin = new Vector2(3f, -25f); brt.offsetMax = new Vector2(-3f, -3f);
                badge.GetComponent<Image>().color = AlertRed;
                badge.GetComponent<Image>().raycastTarget = false;
                var ol = badge.AddComponent<Outline>();
                ol.effectColor = new Color(1f, 0.92f, 0.55f, 1f); ol.effectDistance = new Vector2(2f, -2f);
                var txt = MakeText(badge.transform, "Text", 14f, FontStyles.Bold, TextAlignmentOptions.Center);
                Stretch(txt.rectTransform, Vector2.zero, Vector2.one);
                txt.enableAutoSizing = true; txt.fontSizeMin = 8f; txt.fontSizeMax = 14f;
                badge.SetActive(false);
                badges.Add(brt); badgeTexts.Add(txt);

                // "Go to [Site]" jump button across the bottom of the same site tile.
                int site = i;
                var jb = MakeButton(tile, "Go To Site " + i, "Go to " + c.SiteDisplayName(i), GoGreen, () => JumpToSite(site), out var lbl);
                var jrt = (RectTransform)jb.transform;
                jrt.anchorMin = new Vector2(0f, 0f); jrt.anchorMax = new Vector2(1f, 0f); jrt.pivot = new Vector2(0.5f, 0f);
                jrt.offsetMin = new Vector2(4f, 3f); jrt.offsetMax = new Vector2(-4f, 29f);
                var jol = jb.gameObject.AddComponent<Outline>();
                jol.effectColor = Amber; jol.effectDistance = new Vector2(2f, -2f);
                jb.gameObject.SetActive(false);
                jumpButtons.Add(jb); jumpLabels.Add(lbl); jumpTargets.Add(site);
            }
        }

        void RefreshMap(MainGameColony c)
        {
            if (!MainGamePlanetMapUI.IsShowing) return;
            EnsureMapWidgets(c);
            var map = MainGamePlanetMapUI.Instance;
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 5f);
            for (int i = 0; i < badges.Count && i < c.PlanetSectors.Count; i++)
            {
                var p = c.ActiveSiteAgeProblem(i);
                bool show = p != null;
                if (badges[i] != null && badges[i].gameObject.activeSelf != show) badges[i].gameObject.SetActive(show);
                if (jumpButtons[i].gameObject.activeSelf != show) jumpButtons[i].gameObject.SetActive(show);
                var tl = TileLabel(map?.GuideSectorTile(i));
                if (tl != null && i < tileMargins.Count)
                {
                    var m = tileMargins[i];
                    // Keep the tile text between the badge (top) and the jump button (bottom).
                    tl.margin = show ? new Vector4(m.x, m.y + 22f, m.z, m.w + 26f) : m;
                }
                if (!show) continue;
                badges[i].transform.SetAsLastSibling();
                jumpButtons[i].transform.SetAsLastSibling();
                int dLeft = c.SiteTroubleDaysLeft(p);
                badgeTexts[i].text = MainGameUiText.SanitizeForTmp($"TROUBLE · {MainGameAgeEventData.Short(dLeft)} · {MainGameColony.SiteAgeProblemTitle(p.problemId).ToUpperInvariant()}");
                badgeTexts[i].color = c.SiteTroubleIsCritical(p) ? new Color(1f, 1f, 1f, 1f) : new Color(1f, 0.93f, 0.78f, 1f);
                string here = i == c.ActiveCampIndex ? " (you are here)" : "";
                jumpLabels[i].text = MainGameUiText.SanitizeForTmp($"Go to {c.SiteDisplayName(i)}{here}");
                jumpButtons[i].GetComponent<Image>().color = Color.Lerp(GoGreen, new Color(0.25f, 0.8f, 0.45f, 1f), pulse);
            }
        }

        /// <summary>Guide: the "Go to [Site]" jump button on the Planet Map for a site, if visible.</summary>
        public RectTransform GuideJumpButton(int site)
        {
            if (!MainGamePlanetMapUI.IsShowing) return null;
            for (int k = 0; k < jumpButtons.Count; k++)
                if (jumpTargets[k] == site && jumpButtons[k].gameObject.activeInHierarchy)
                    return (RectTransform)jumpButtons[k].transform;
            return null;
        }

        public int BannerSite => banner != null && banner.gameObject.activeSelf ? bannerSite : -1;
        public bool OnsitePanelVisible => onsite != null && onsite.gameObject.activeSelf;

        const float OnsiteDefaultTop = -150f;
        const float OnsiteObjectiveGap = 12f;

        // Keep the on-site trouble card just below the Objective Box; restore its original spot when that box is hidden.
        void LayoutOnsite()
        {
            if (onsite == null) return;
            float top = OnsiteDefaultTop;
            if (MainGameObjectiveBoxUI.TryGetVisibleBounds(out Vector3 bl, out Vector3 tr))
            {
                var parent = onsite.parent as RectTransform;
                if (parent != null)
                {
                    float bottom = parent.InverseTransformPoint(bl).y;
                    float scale = canvas != null ? Mathf.Max(0.01f, canvas.scaleFactor) : 1f;
                    float objectiveScale = MainGameObjectiveBoxUI.Instance.CanvasScale;
                    // Account for both panels' outlines (1.5 px and 2.5 px).
                    float gap = OnsiteObjectiveGap + 2.5f + 1.5f * objectiveScale / scale;
                    float below = bottom - parent.rect.yMax - gap;
                    top = Mathf.Min(OnsiteDefaultTop, below);
                }
            }
            if (Mathf.Abs(onsite.anchoredPosition.y - top) > 0.01f)
                onsite.anchoredPosition = new Vector2(onsite.anchoredPosition.x, top);
        }

        void LateUpdate()
        {
            LayoutOnsite();
            if (Time.unscaledTime < nextTick) { PulseBadges(); return; }
            nextTick = Time.unscaledTime + 0.25f;
            Refresh();
        }

        void PulseBadges()
        {
            float pulse = 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * 5f);
            foreach (var b in badges)
                if (b != null && b.gameObject.activeSelf)
                {
                    // HGW-399: under 15 days left the badge turns urgent bright red and pulses faster.
                    int idx = badges.IndexOf(b);
                    var cc = Colony;
                    var bp = cc != null && idx >= 0 && idx < cc.PlanetSectors.Count ? cc.ActiveSiteAgeProblem(idx) : null;
                    if (cc != null && cc.SiteTroubleIsCritical(bp))
                    {
                        float fast = 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 9f);
                        b.GetComponent<Image>().color = new Color(1f, 0.08f + 0.12f * fast, 0.06f, 1f);
                    }
                    else b.GetComponent<Image>().color = new Color(AlertRed.r, AlertRed.g * pulse + 0.05f, AlertRed.b * pulse + 0.05f, 1f);
                }
        }

        public void Refresh()
        {
            var c = Colony;
            bool playing = c != null && c.TerraformChapterActive && !c.ContractCancelled;
            if (!playing)
            {
                if (banner.gameObject.activeSelf) banner.gameObject.SetActive(false);
                if (onsite.gameObject.activeSelf) onsite.gameObject.SetActive(false);
                return;
            }
            c.EnsureSiteAgeProblems();

            bool blocked = PauseMenuUI.IsOpen || MainGameSpectate.IsActive || GameOverUI.AnyVisible || MainGameDecisionWindowUI.IsOpen;
            bool mapOpen = MainGamePlanetMapUI.IsShowing;

            // HUD banner: another site has an active Age problem.
            bool showBanner = !blocked && !mapOpen && c.TryGetRemoteSiteAgeProblem(out int rs, out var rp);
            if (showBanner)
            {
                c.TryGetRemoteSiteAgeProblem(out rs, out rp);
                bannerSite = rs;
                string name = c.SiteDisplayName(rs);
                int rLeft = c.SiteTroubleDaysLeft(rp);
                bool rCrit = c.SiteTroubleIsCritical(rp);
                bannerTitle.text = MainGameUiText.SanitizeForTmp($"SITE PROBLEM AT {name.ToUpperInvariant()} — {MainGameColony.SiteAgeProblemTitle(rp.problemId).ToUpperInvariant()}");
                bannerSub.text = MainGameUiText.SanitizeForTmp($"Age {MainGameColony.AgeRoman(rp.age)} problem · {MainGameAgeEventData.Span(rLeft)} left, then {MainGameColony.SiteTroubleMissCostText(rp.age)} · go there and resolve it on site");
                bannerSub.color = rCrit ? new Color(1f, 0.28f, 0.22f, 1f) : new Color(0.9f, 0.93f, 1f, 1f);
                bannerGoLabel.text = MainGameUiText.SanitizeForTmp("GO TO " + name.ToUpperInvariant());
                // Sit below the Cross-Site Crisis Alert Banner when that one is showing.
                bool crisisBanner = false;
                var dw = FindAnyObjectByType<MainGameDecisionWindowUI>();
                if (dw != null)
                {
                    var cb = dw.transform.Find("RemoteCrisisAlertBanner");
                    crisisBanner = cb != null && cb.gameObject.activeSelf;
                }
                banner.anchoredPosition = new Vector2(0f, crisisBanner ? -170f : -112f);
            }
            else bannerSite = -1;
            if (banner.gameObject.activeSelf != showBanner) banner.gameObject.SetActive(showBanner);

            // On-site panel: the site in view has an active Age problem.
            var here = c.ActiveSiteAgeProblem(c.ActiveCampIndex);
            bool showOnsite = !blocked && !mapOpen && here != null && !MainGameStarshipInterior.IsOpen;
            if (showOnsite)
            {
                if (onsiteSite != c.ActiveCampIndex && onsiteResult != null) onsiteResult.text = "";
                onsiteSite = c.ActiveCampIndex;
                string name = c.SiteDisplayName(c.ActiveCampIndex);
                onsiteTitle.text = MainGameUiText.SanitizeForTmp($"SITE PROBLEM — {name.ToUpperInvariant()}\nAGE {MainGameColony.AgeRoman(here.age)}: {MainGameColony.SiteAgeProblemTitle(here.problemId).ToUpperInvariant()}");
                int hLeft = c.SiteTroubleDaysLeft(here);
                string hCol = c.SiteTroubleIsCritical(here) ? "#FF3B30" : "#FFB347";
                onsiteBody.text = MainGameUiText.SanitizeForTmp($"<color={hCol}><b>{MainGameAgeEventData.Span(hLeft)} left, then {MainGameColony.SiteTroubleMissCostText(here.age)}</b></color>\n{c.SiteAgeProblemDetail(here)}\n<color=#FFD67A>On-site fix:</color> {c.SiteAgeProblemFix(here)}");
            }
            if (onsite.gameObject.activeSelf != showOnsite) onsite.gameObject.SetActive(showOnsite);
            LayoutOnsite();

            RefreshMap(c);
            PulseBadges();
        }
    }
}
