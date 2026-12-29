using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>HGW-408 stage 3: zoom into the active camp's region and scan its local ? deposits.</summary>
    public sealed partial class MainGamePlanetMapUI
    {
        const float RegionW = 900f, RegionH = 560f;
        GameObject regionView;
        RectTransform regionBoard, regionPins;
        RawImage regionBoardImg;
        Texture2D regionTex;
        TextMeshProUGUI regionTitle, regionHint;
        Button regionBackBtn, regionActionsBtn;
        RectTransform regionCamp;
        bool regionOpen;
        float regionOpenedAt;
        float nextRegionRefresh;
        Vector2 regionCenter;
        float regionScale = 1f;
        int prologueTile = -1;
        readonly List<(Button b, Image bg, Outline ring, TextMeshProUGUI t)> regionPinPool = new();
        readonly List<int> regionPinTiles = new();
        readonly Dictionary<int, RectTransform> regionPinByTile = new();

        public bool RegionViewOpen => regionOpen && IsShowing;
        public RectTransform GuideRegionBack => RegionViewOpen && regionBackBtn != null ? (RectTransform)regionBackBtn.transform : null;
        public RectTransform GuideRegionEntry
        {
            get
            {
                var c = Colony;
                if (c == null || !IsShowing) return null;
                int i = prologueMode ? 0 : c.ActiveCampIndex;
                return prologueMode ? GuideSectorTile(0) : GuideSectorTarget(i);
            }
        }

        public RectTransform RegionPinRect(int tile)
        {
            if (!RegionViewOpen) return null;
            if (regionPinByTile.TryGetValue(tile, out var rt) && rt != null) return rt;
            var d = MainGameRegionScan.At(Colony, tile);
            if (d != null) foreach (int t in d.Tiles) if (regionPinByTile.TryGetValue(t, out rt) && rt != null) return rt;
            return null;
        }

        public int PrologueRegionTile => prologueTile;

        /// <summary>The ? the guide points at inside the regional view.</summary>
        public RectTransform GuideRegionPin
        {
            get
            {
                var c = Colony;
                if (c == null || !RegionViewOpen) return null;
                if (prologueMode)
                {
                    var list = MainGameRegionScan.PrologueAllowed(c);
                    return list.Count > 0 ? RegionPinRect(list[0].Tile) : null;
                }
                var d = PreferredRegionDeposit(c);
                return d != null ? RegionPinRect(d.Tile) : null;
            }
        }

        static MainGameRegionDeposit PreferredRegionDeposit(MainGameColony c)
        {
            if (MainGameObjectiveBoxUI.NeedsIronForRover(c))
            {
                var iron = MainGameRegionScan.NearestHidden(c, MainGameRegionDepositKind.Iron);
                if (iron != null) return iron;
            }
            foreach (var x in MainGameRegionScan.Deposits(c)) if (x.Hidden && x.Legacy == null && (x.Kind == MainGameRegionDepositKind.Minerals || x.Kind == MainGameRegionDepositKind.Regolith)) return x;
            var m = MainGameRegionScan.NearestHidden(c, MainGameRegionDepositKind.Minerals)
                ?? MainGameRegionScan.NearestHidden(c, MainGameRegionDepositKind.Regolith);
            if (m != null) return m;
            foreach (var d in MainGameRegionScan.Deposits(c)) if (d.Hidden) return d;
            return null;
        }

        /// <summary>Iron guidance: region, then the ?, then SCAN.</summary>
        public RectTransform GuideIronScanTarget(MainGameColony c, out string label)
        {
            label = "geoscape action";
            if (!clean || c == null || !MainGameObjectiveBoxUI.IronScanWanted(c)) return GuideGeoscapeActionButton;
            if (geoscapeScanning || c.ActiveGlobeAnomaly != null || EventBannerVisible) return GuideGeoscapeActionButton;
            if (!regionOpen) { label = "region entry"; return GuideRegionEntry; }
            var sel = c.FindGlobeAnomaly(selectedAnomalyId);
            var iron = MainGameRegionScan.NearestHidden(c, MainGameRegionDepositKind.Iron);
            if (sel != null && iron != null && iron.Has(MainGameRegionScan.ViewTile(c, sel))) return GuideGeoscapeActionButton;
            label = "region pin";
            return GuideRegionPin ?? GuideGeoscapeActionButton;
        }

        void BuildRegionView()
        {
            var root = mapImage.transform.parent;
            regionView = new GameObject("Globe Region View", typeof(RectTransform), typeof(Image));
            regionView.transform.SetParent(root, false);
            var rt = (RectTransform)regionView.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            regionView.GetComponent<Image>().color = new Color(0.02f, 0.04f, 0.10f, 1f);
            rt.SetSiblingIndex(mapImage.transform.GetSiblingIndex() + 1);

            var mid = new Vector2(0.5f, 0.5f);
            var frame = Card(rt, "Region Map Frame", mid, new Vector2(-40f, 40f), new Vector2(RegionW + 20f, RegionH + 92f));
            frame.GetComponent<Image>().raycastTarget = false;
            var boardGo = new GameObject("Region Board", typeof(RectTransform), typeof(RawImage));
            boardGo.transform.SetParent(frame.transform, false);
            regionBoard = Place(boardGo.transform, null, new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(RegionW, RegionH));
            regionBoardImg = boardGo.GetComponent<RawImage>();
            regionBoardImg.raycastTarget = false;

            var pinsGo = new GameObject("Region Pins", typeof(RectTransform));
            pinsGo.transform.SetParent(regionBoard, false);
            regionPins = Place(pinsGo.transform, null, mid, Vector2.zero, new Vector2(RegionW, RegionH));

            var campGo = new GameObject("Region Camp", typeof(RectTransform), typeof(Image));
            campGo.transform.SetParent(regionPins, false);
            regionCamp = Place(campGo.transform, null, mid, Vector2.zero, new Vector2(92f, 34f));
            var ci = campGo.GetComponent<Image>(); ci.color = new Color(0.06f, 0.30f, 0.22f, 1f); ci.raycastTarget = false;
            var co = campGo.AddComponent<Outline>(); co.effectColor = new Color(0.4f, 1f, 0.5f, 1f); co.effectDistance = new Vector2(2f, -2f);
            var cl = Label(regionCamp, "Text", "CAMP", 17f, FontStyles.Bold, Vector2.zero, new Vector2(90f, 32f), TextAlignmentOptions.Center);
            cl.color = new Color(0.7f, 1f, 0.75f, 1f);

            regionTitle = Label(frame.transform, "Region Title", "", 26f, FontStyles.Bold, Vector2.zero, Vector2.zero, TextAlignmentOptions.Center);
            Place(regionTitle, frame.transform, new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(RegionW - 20f, 34f));
            regionTitle.color = GGold; Fit(regionTitle, 26f, 16f);
            regionHint = Label(frame.transform, "Region Hint", "", 18f, FontStyles.Normal, Vector2.zero, Vector2.zero, TextAlignmentOptions.Center);
            Place(regionHint, frame.transform, new Vector2(0.5f, 1f), new Vector2(0f, -44f), new Vector2(RegionW - 20f, 26f));
            regionHint.color = new Color(0.85f, 0.9f, 1f, 1f); Fit(regionHint, 18f, 12f);

            regionBackBtn = GButton(rt, "Region Back To Globe", "< BACK TO GLOBE", new Vector2(1f, 1f), new Vector2(-20f, -96f), new Vector2(260f, 52f), GBlue,
                CloseRegionView, 19f, out _);
            var bo = regionBackBtn.gameObject.AddComponent<Outline>(); bo.effectColor = GGold; bo.effectDistance = new Vector2(1.5f, -1.5f);
            regionActionsBtn = GButton(rt, "Region Actions", "REGION ACTIONS", new Vector2(1f, 1f), new Vector2(-20f, -158f), new Vector2(260f, 44f), GBlue,
                () =>
                {
                    var c = Colony;
                    if (c == null) return;
                    selected = c.ActiveCampIndex;
                    activeGeoscapeEvent = default;
                    if (eventBanner != null) eventBanner.SetActive(false);
                    sectorCardOpen = !sectorCardOpen; sectorMore = sectorCardOpen; selectedAnomalyId = "";
                    Refresh();
                }, 16f, out _);
            regionView.SetActive(false);
        }

        public void OpenRegionView()
        {
            var c = Colony;
            if (!clean || c == null || !IsShowing) return;
            if (regionView == null) BuildRegionView();
            regionOpen = true;
            regionOpenedAt = Time.unscaledTime;
            regionView.SetActive(true);
            regionView.transform.SetSiblingIndex(mapImage.transform.GetSiblingIndex() + 1);
            regionActionsBtn.gameObject.SetActive(!prologueMode);
            drawer = 0; sectorCardOpen = false; sectorMore = false; pickingCrewRoles = false;
            MainGameRegionScan.Invalidate();
            if (!prologueMode)
            {
                selected = c.ActiveCampIndex;
                c.AdoptLegacyRegionScans();
                var active = c.ActiveGlobeAnomaly;
                selectedAnomalyId = active != null && MainGameRegionScan.ViewTile(c, active) >= 0 && active.sectorIndex == c.ActiveCampIndex ? active.id : "";
            }
            else
            {
                selectedAnomalyId = MainGamePrologueGlobe.Scanning(c) ? MainGamePrologueGlobe.PinId : "";
                prologueTile = MainGamePrologueGlobe.Scanning(c) ? (MainGamePrologueGlobe.RunningTile >= 0 ? MainGamePrologueGlobe.RunningTile : MainGamePrologueGlobe.CachedTargetTile()) : -1;
            }
            LayoutRegionBoard(c);
            RefreshRegionView(c);
            Refresh();
            RefreshGeoscapeUi(c);
        }

        public void CloseRegionView()
        {
            if (!regionOpen) return;
            HideRegionView();
            var c = Colony;
            if (c == null) return;
            if (prologueMode) { if (!MainGamePrologueGlobe.Scanning(c)) { selectedAnomalyId = ""; MainGamePrologueGlobe.ExtraRequested = false; } prologueTile = -1; }
            else
            {
                sectorCardOpen = false; sectorMore = false; pickingCrewRoles = false;
                var sel = c.FindGlobeAnomaly(selectedAnomalyId);
                if (sel != null && MainGameRegionScan.HidesGlobePin(c, sel) && c.ActiveGlobeScanId != sel.id) selectedAnomalyId = "";
            }
            Refresh();
            RefreshGeoscapeUi(c);
        }

        void HideRegionView()
        {
            regionOpen = false;
            if (regionView != null) regionView.SetActive(false);
            PlaceEventBanner(false);
        }

        void PlaceEventBanner(bool side)
        {
            if (!clean || eventBanner == null) return;
            var rt = (RectTransform)eventBanner.transform;
            if (side) { Place(rt, null, new Vector2(1f, 0.5f), new Vector2(-20f, 60f), new Vector2(520f, 204f)); rt.localScale = Vector3.one * 0.9f; }
            else { Place(rt, null, new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(520f, 204f)); rt.localScale = Vector3.one * 1.15f; }
        }

        void LayoutRegionBoard(MainGameColony c)
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null) return;
            Vector2 home = MainGameRegionScan.TilePos(ctrl, MainGameRegionScan.HomeTile(c));
            Vector2 min = home, max = home;
            foreach (var d in MainGameRegionScan.Deposits(c)) { min = Vector2.Min(min, d.Pos); max = Vector2.Max(max, d.Pos); }
            if (prologueMode) foreach (var d in MainGameRegionScan.PrologueAllowed(c)) { min = Vector2.Min(min, d.Pos); max = Vector2.Max(max, d.Pos); }
            Vector2 size = max - min;
            float span = Mathf.Max(size.x, size.y, 40f);
            regionCenter = (min + max) * 0.5f;
            float sx = (RegionW - 160f) / Mathf.Max(size.x, span * 0.5f);
            float sy = (RegionH - 120f) / Mathf.Max(size.y, span * 0.5f);
            regionScale = Mathf.Min(sx, sy);

            const int tw = 900, th = 560;
            if (regionTex == null) { regionTex = new Texture2D(tw, th, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp }; regionBoardImg.texture = regionTex; }
            var px = new Color32[tw * th];
            float k = tw / RegionW;
            Vector2 hp = RegionPoint(home);
            float hx = (hp.x + RegionW / 2f) * k, hy = (hp.y + RegionH / 2f) * k;
            float cell = 5f;
            if (ctrl.TryGetCell(MainGameRegionScan.HomeTile(c), out Vector2Int c0))
                cell = Vector3.Distance(GameDevTV.RTS.Player.ColonyTileGrid.CellToWorld(c0, 0f), GameDevTV.RTS.Player.ColonyTileGrid.CellToWorld(c0 + Vector2Int.right, 0f));
            float ringStep = Mathf.Max(12f, cell * 4f * regionScale * k);
            // HGW-407 pass 4: a crisp hex survey map with contour lines.
            const float hr = 18f;
            float hw = hr * 1.7320508f;
            Color low = new Color(0.07f, 0.10f, 0.19f), high = new Color(0.30f, 0.17f, 0.13f);
            Color grid = new Color(0.45f, 0.62f, 0.85f);
            for (int yy = 0; yy < th; yy++)
                for (int xx = 0; xx < tw; xx++)
                {
                    float n = Mathf.PerlinNoise(xx * 0.008f + 3.1f, yy * 0.008f + 7.7f) * 0.75f + Mathf.PerlinNoise(xx * 0.03f + 1.3f, yy * 0.03f + 2.9f) * 0.25f;
                    float band = Mathf.Floor(n * 8f) / 8f;
                    Color col = Color.Lerp(low, high, Mathf.Clamp01((band - 0.25f) * 2f));
                    float edge = Mathf.Repeat(n * 8f, 1f);
                    if (edge < 0.04f) col = Color.Lerp(col, new Color(0.85f, 0.62f, 0.45f), 0.18f);
                    float q = (xx * 0.5773503f - yy / 3f) / hr, r = (yy * 2f / 3f) / hr;
                    float s = -q - r;
                    float rq = Mathf.Round(q), rr = Mathf.Round(r), rs = Mathf.Round(s);
                    float dq = Mathf.Abs(rq - q), dr = Mathf.Abs(rr - r), ds = Mathf.Abs(rs - s);
                    if (dq > dr && dq > ds) rq = -rr - rs; else if (dr > ds) rr = -rq - rs;
                    float cx = hw * (rq + rr * 0.5f), cy = hr * 1.5f * rr;
                    float ax = Mathf.Abs(xx - cx), ay = Mathf.Abs(yy - cy);
                    float hd = Mathf.Max(ax, ax * 0.5f + ay * 0.8660254f);
                    if (hd > hw * 0.5f - 0.8f) col = Color.Lerp(col, grid, 0.22f);
                    float dist = Mathf.Sqrt((xx - hx) * (xx - hx) + (yy - hy) * (yy - hy));
                    float m = Mathf.Repeat(dist, ringStep);
                    if (dist > 4f && m < 1.5f) col = Color.Lerp(col, GGold, 0.3f);
                    px[yy * tw + xx] = col;
                }
            regionTex.SetPixels32(px);
            regionTex.Apply(false);
            regionCamp.anchoredPosition = RegionPoint(home);
        }

        Vector2 RegionPoint(Vector2 world) => (world - regionCenter) * regionScale;

        void TickRegionView(MainGameColony c)
        {
            if (!regionOpen || regionView == null) return;
            float k = Mathf.Clamp01((Time.unscaledTime - regionOpenedAt) / 0.25f);
            float s = Mathf.Lerp(0.55f, 1f, 1f - (1f - k) * (1f - k));
            regionBoard.parent.localScale = Vector3.one * s;
            if (Time.unscaledTime >= nextRegionRefresh)
            {
                nextRegionRefresh = Time.unscaledTime + 0.25f;
                RefreshRegionView(c);
            }
        }

        void EnsureRegionPin(int i)
        {
            while (regionPinPool.Count <= i)
            {
                int idx = regionPinPool.Count;
                var b = GButton(regionPins, "Region Pin " + idx, "?", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(44f, 44f), GNavy,
                    () => OnRegionPin(idx), 26f, out var t);
                var o = b.gameObject.AddComponent<Outline>();
                regionPinPool.Add((b, b.GetComponent<Image>(), o, t));
                regionPinTiles.Add(-1);
            }
        }

        void OnRegionPin(int idx)
        {
            var c = Colony;
            if (c == null || idx >= regionPinTiles.Count) return;
            SelectRegionDeposit(regionPinTiles[idx]);
        }

        public void SelectRegionDeposit(int tile)
        {
            var c = Colony;
            if (c == null || tile < 0) return;
            if (prologueMode)
            {
                if (MainGamePrologueGlobe.Current(c) == MainGamePrologueGlobe.Survey.None) return;
                if (MainGamePrologueGlobe.Scanning(c)) { selectedAnomalyId = MainGamePrologueGlobe.PinId; RefreshPrologue(c); return; }
                bool ok = false;
                foreach (var d in MainGameRegionScan.PrologueAllowed(c)) if (d.Has(tile)) { ok = true; break; }
                if (!ok) return;
                prologueTile = tile;
                selectedAnomalyId = MainGamePrologueGlobe.PinId;
                noteText.text = "";
                RefreshPrologue(c);
                RefreshRegionView(c);
                return;
            }
            var dep = MainGameRegionScan.At(c, tile);
            if (dep == null) return;
            sectorCardOpen = false; sectorMore = false;
            if (!dep.Hidden)
            {
                selectedAnomalyId = "";
                noteText.text = MainGameUiText.SanitizeForTmp($"{dep.Label} deposit found. Build on it back at camp.");
            }
            else selectedAnomalyId = c.EnsureRegionScan(dep).id;
            RefreshGeoscapeUi(c);
            RefreshRegionView(c);
        }

        void RefreshRegionView(MainGameColony c)
        {
            if (!regionOpen || regionView == null || c == null) return;
            var shown = new List<MainGameRegionDeposit>();
            int hidden = 0;
            if (prologueMode)
            {
                var allowed = MainGameRegionScan.PrologueAllowed(c);
                shown.AddRange(allowed);
                hidden = allowed.Count;
                foreach (var d in MainGameRegionScan.Deposits(c)) if (!d.Hidden) shown.Add(d);
                if (prologueTile >= 0 && !MainGamePrologueGlobe.Scanning(c))
                {
                    bool still = false;
                    foreach (var d in allowed) if (d.Has(prologueTile)) still = true;
                    if (!still) { prologueTile = -1; selectedAnomalyId = ""; }
                }
            }
            else
            {
                foreach (var d in MainGameRegionScan.Deposits(c)) { shown.Add(d); if (d.Hidden) hidden++; }
                var sel = c.FindGlobeAnomaly(selectedAnomalyId);
                if (sel != null && MainGameRegionScan.ViewTile(c, sel) >= 0 && !sel.completed)
                {
                    var sd = MainGameRegionScan.At(c, MainGameRegionScan.ViewTile(c, sel));
                    if (sd != null && !sd.Hidden && c.ActiveGlobeScanId != sel.id) selectedAnomalyId = "";
                }
            }
            string name = prologueMode ? "Landing Basin" : c.ActiveCamp.Def.Name;
            regionTitle.text = MainGameUiText.SanitizeForTmp($"{name.ToUpperInvariant()}  ·  {hidden} ?");
            regionHint.text = hidden > 0 ? "Click a ? and press SCAN to find out what is there."
                : prologueMode ? "No scans needed right now." : "Every deposit here has been found.";
            if (hidden > 0 && geoscapeScanning && (prologueMode ? MainGamePrologueGlobe.Scanning(c) : MainGameRegionScan.IsRegionScan(c.ActiveGlobeAnomaly))) regionHint.text = "Scanning...";

            regionPinByTile.Clear();
            var placed = new List<Rect> { new Rect(regionCamp.anchoredPosition - new Vector2(56f, 27f), new Vector2(112f, 54f)) };
            var selA = prologueMode ? null : c.FindGlobeAnomaly(selectedAnomalyId);
            int selTile = prologueMode ? (selectedAnomalyId == MainGamePrologueGlobe.PinId ? prologueTile : -1) : MainGameRegionScan.ViewTile(c, selA);
            int runTile = prologueMode ? (MainGamePrologueGlobe.Scanning(c) ? (MainGamePrologueGlobe.RunningTile >= 0 ? MainGamePrologueGlobe.RunningTile : MainGamePrologueGlobe.CachedTargetTile()) : -1) : MainGameRegionScan.ViewTile(c, c.ActiveGlobeAnomaly);
            for (int i = 0; i < shown.Count; i++)
            {
                EnsureRegionPin(i);
                var d = shown[i];
                var p = regionPinPool[i];
                regionPinTiles[i] = d.Tile;
                var prt = (RectTransform)p.b.transform;
                if (!p.b.gameObject.activeSelf) p.b.gameObject.SetActive(true);
                bool isSel = d.Hidden && selTile >= 0 && d.Has(selTile);
                bool isRun = d.Hidden && runTile >= 0 && d.Has(runTile);
                Vector2 size = d.Hidden ? new Vector2(44f, 44f) : new Vector2(96f, 28f);
                Vector2 pos = RegionPoint(d.Pos);
                pos.x = Mathf.Clamp(pos.x, -RegionW / 2f + size.x / 2f, RegionW / 2f - size.x / 2f);
                pos.y = Mathf.Clamp(pos.y, -RegionH / 2f + size.y / 2f, RegionH / 2f - size.y / 2f);
                Vector2 origin = pos;
                Vector2 pad = size + new Vector2(14f, 14f);
                for (int tries = 0; tries < 120; tries++)
                {
                    var r = new Rect(pos - pad / 2f, pad);
                    bool hit = false;
                    foreach (var o in placed) if (o.Overlaps(r)) { hit = true; break; }
                    if (!hit) break;
                    float ang = tries * 0.7f, rad = 12f + tries * 2.5f;
                    pos = origin + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rad;
                    pos.x = Mathf.Clamp(pos.x, -RegionW / 2f + size.x / 2f + 6f, RegionW / 2f - size.x / 2f - 6f);
                    pos.y = Mathf.Clamp(pos.y, -RegionH / 2f + size.y / 2f + 6f, RegionH / 2f - size.y / 2f - 6f);
                }
                placed.Add(new Rect(pos - pad / 2f, pad));
                prt.anchoredPosition = pos;
                prt.sizeDelta = size;
                if (d.Hidden)
                {
                    p.t.fontSizeMax = 26f;
                    string glyph = "?";
                    if (isRun)
                    {
                        float prog = prologueMode ? MainGamePrologueGlobe.Progress01() : c.ActiveGlobeAnomaly.Progress01;
                        glyph = $"{Mathf.RoundToInt(prog * 100f)}%";
                        p.t.fontSizeMax = 15f;
                    }
                    p.t.text = glyph;
                    p.bg.color = isSel ? GGold : GNavy;
                    p.t.color = isSel ? GInk : GGold;
                    p.ring.effectColor = isRun ? new Color(0.45f, 1f, 0.75f, 1f) : GGold;
                    p.ring.effectDistance = isSel || isRun ? new Vector2(3f, -3f) : new Vector2(1.5f, -1.5f);
                }
                else
                {
                    var col = MainGameRegionScan.KindColor(d.Kind);
                    p.t.fontSizeMax = 15f;
                    p.t.text = MainGameUiText.SanitizeForTmp(MainGameRegionScan.KindName(d.Kind).ToUpperInvariant());
                    p.bg.color = new Color(0.05f, 0.09f, 0.16f, 0.95f);
                    p.t.color = col;
                    p.ring.effectColor = col;
                    p.ring.effectDistance = new Vector2(1.5f, -1.5f);
                }
                regionPinByTile[d.Tile] = prt;
            }
            for (int i = shown.Count; i < regionPinPool.Count; i++)
                if (regionPinPool[i].b.gameObject.activeSelf) regionPinPool[i].b.gameObject.SetActive(false);
            regionCamp.SetAsLastSibling();
        }

        void RefreshRegionCard(MainGameColony c, MainGameGlobeAnomalySave a)
        {
            if (!clean || a == null || !anomalyCard.activeSelf) return;
            if (!MainGameRegionScan.IsRegionScan(a) && MainGameRegionScan.ViewTile(c, a) < 0) return;
            var d = a.sectorIndex == c.ActiveCampIndex ? MainGameRegionScan.At(c, MainGameRegionScan.ViewTile(c, a)) : null;
            if (a.completed && d != null && d.Hidden) d = null;
            if (a.completed)
            {
                string what = d != null ? d.Label : a.name;
                anomalyHeaderText.text = "DEPOSIT FOUND";
                anomalyTitleText.text = MainGameUiText.SanitizeForTmp(what);
                anomalyDetailText.text = "This deposit is revealed and ready to build on at camp.";
                anomalyProgressText.text = "REVEALED";
                anomalyActionBtnLabel.text = "RETURN TO CAMP";
            }
            else
            {
                anomalyHeaderText.text = "? UNKNOWN DEPOSIT";
                anomalyTitleText.text = "Unscanned Site";
                anomalyDetailText.text = "Scan it to find out what is there.";
                bool scanningThis = geoscapeScanning && c.ActiveGlobeScanId == a.id;
                anomalyActionBtnLabel.text = scanningThis ? "PAUSE SCAN" : "SCAN";
            }
        }

        /// <summary>Objective Box scan button on the clean Globe: go into the regional view.</summary>
        bool FocusRegionScan(MainGameColony c)
        {
            if (!clean) return false;
            var d = PreferredRegionDeposit(c);
            if (d == null) return false;
            if (!regionOpen) OpenRegionView();
            SelectRegionDeposit(d.Tile);
            return true;
        }
    }
}
