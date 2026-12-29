using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using TMPro;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>World Canvas + TMP UGUI labels (?, OK, etc.) — not 3D TextMesh / TextMeshPro.</summary>
    public class MainGameWorldQuestionLabel : MonoBehaviour
    {
        const float WorldCanvasScale = 0.072f;

        /// <summary>Create or upgrade the Question child under a deposit / node mark root.</summary>
        public static MainGameWorldQuestionLabel EnsureOnMarkRoot(
            Transform root,
            string text,
            float fontSize,
            Color color)
        {
            if (root == null) return null;

            foreach (var legacy in root.GetComponents<TextMeshPro>())
                Object.Destroy(legacy);

            Transform question = root.Find("Question");
            if (question == null)
                return CreateChild(root, text, fontSize, color, "Question", WorldCanvasScale, Vector3.zero);

            var label = question.GetComponent<MainGameWorldQuestionLabel>();
            if (label == null)
                label = question.gameObject.AddComponent<MainGameWorldQuestionLabel>();
            var tmp = question.GetComponent<TextMeshProUGUI>();
            ApplyTextStyle(tmp, text, fontSize, color);
            question.localScale = Vector3.one * WorldCanvasScale;
            HideGroundHalo(root);
            EnsureGlyphRing(question, text == "?", fontSize);
            return label;
        }

        /// <summary>Ice markers and other spawns that only need the glyph child.</summary>
        public static MainGameWorldQuestionLabel Create(Transform parent, float fontSize, Color color) =>
            CreateLabel(parent, "?", fontSize, color);

        public static MainGameWorldQuestionLabel CreateLabel(
            Transform parent,
            string text,
            float fontSize,
            Color color,
            string childName = "Question",
            float canvasScale = -1f,
            Vector3? localPosition = null)
        {
            if (canvasScale < 0f) canvasScale = WorldCanvasScale;
            return CreateChild(parent, text, fontSize, color, childName, canvasScale, localPosition ?? Vector3.zero);
        }

        static MainGameWorldQuestionLabel CreateChild(
            Transform parent,
            string text,
            float fontSize,
            Color color,
            string childName,
            float canvasScale,
            Vector3 localPosition)
        {
            var existing = parent.Find(childName);
            if (existing != null)
                Object.Destroy(existing.gameObject);

            var go = new GameObject(childName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = Vector3.one * canvasScale;

            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = PlayerInput.Instance != null
                ? PlayerInput.Instance.GameplayCamera
                : Camera.main;

            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(72f, 72f);

            var tmp = go.AddComponent<TextMeshProUGUI>();
            ApplyTextStyle(tmp, text, fontSize, color);
            var label = go.AddComponent<MainGameWorldQuestionLabel>();
            HideGroundHalo(parent);
            EnsureGlyphRing(go.transform, text == "?", fontSize);
            return label;
        }

        static void ApplyTextStyle(TextMeshProUGUI tmp, string text, float fontSize, Color color)
        {
            if (tmp == null) return;
            tmp.text = text ?? "?";
            tmp.fontSize = fontSize;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            tmp.fontStyle = FontStyles.Bold;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.enableAutoSizing = false;
            tmp.outlineWidth = 0.25f;
            tmp.outlineColor = new Color(0.05f, 0.02f, 0.08f, 1f);
            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
            if (font != null)
                tmp.font = font;
        }

        /// <summary>Convert every sector-node mark and legacy 3D TMP still in the scene.</summary>
        public static void UpgradeAllSectorQuestionMarks()
        {
            if (!MainGameController.IsActive) return;
            var sectors = SectorManager.Instance?.Sectors;
            if (sectors == null) return;
            float font = MainGameIceMarkers.MarkerFontSize;
            var mystery = new Color(1f, 0.92f, 0.2f, 1f);
            for (int s = 0; s < sectors.Count; s++)
            {
                var sector = sectors[s];
                if (sector?.Nodes == null) continue;
                for (int n = 0; n < sector.Nodes.Count; n++)
                {
                    var node = sector.Nodes[n];
                    if (node?.questionMarkGO == null) continue;
                    string label = string.IsNullOrEmpty(node.labelOverride) ? "?" : node.labelOverride;
                    Color c = node.type == SectorNode.NodeType.Feature
                        ? new Color(0.55f, 0.95f, 1f)
                        : mystery;
                    if (label == "?") c = mystery;
                    EnsureOnMarkRoot(node.questionMarkGO.transform, label, font, c);
                }
            }
        }

        Vector3 baseLocalPos;
        bool hasBaseLocalPos;

        void LateUpdate()
        {
            TickDeclutter();
            UpdateGlyphRing();
            if (!MainGameController.IsActive && !MainGameController.IsMainGamePlayScene()) return;
            Camera cam = PlayerInput.Instance != null ? PlayerInput.Instance.GameplayCamera : null;
            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            var canvas = GetComponent<Canvas>();
            if (canvas != null && canvas.worldCamera == null)
                canvas.worldCamera = cam;
            // HGW-407: outdoor ? markers stay hidden while the Starship cutaway is open.
            bool showLabel = !GameDevTV.RTS.UI.MainGameShipView3D.IsOpen;
            if (showLabel && name == "Question" && MainGamePrologueGlobe.Active)
            {
                var q = GetComponent<TextMeshProUGUI>();
                if (q != null && q.text == "?") showLabel = false; // HGW-408: Prologue ? pins live on the Globe
            }
            if (canvas != null && canvas.enabled != showLabel) canvas.enabled = showLabel;
            var iceRoot = transform.parent;
            if (iceRoot != null && iceRoot.name.StartsWith("IceMarker_?", System.StringComparison.Ordinal))
            {
                var ped = iceRoot.Find("Pedestal");
                var pr = ped != null ? ped.GetComponent<MeshRenderer>() : null;
                bool pedOn = !MainGamePrologueGlobe.Active;
                if (pr != null && pr.enabled != pedOn) pr.enabled = pedOn;
            }

            if (!hasBaseLocalPos)
            {
                baseLocalPos = transform.localPosition;
                hasBaseLocalPos = true;
            }
            transform.localPosition = baseLocalPos;

            // Keep on-screen '?' markers clear of the top HUD banner & Ship Battery box.
            float sw = Screen.width, sh = Screen.height;
            if (sw > 0f && sh > 0f)
            {
                Vector3 baseWorld = transform.position;
                Vector3 sp = cam.WorldToScreenPoint(baseWorld);
                if (sp.z > 0.5f && sp.x >= 0f && sp.x <= sw)
                {
                    float scale = Mathf.Pow(2f, Mathf.Lerp(Mathf.Log(sw / 1920f, 2f), Mathf.Log(sh / 1080f, 2f), 0.5f));
                    float topReserve = (GameDevTV.RTS.UI.MainGameUiLayout.BannerHeight + 18f) * scale + 28f * scale;
                    float batteryHalfW = 470f * scale;
                    if (Mathf.Abs(sp.x - sw * 0.5f) < batteryHalfW)
                        topReserve = (GameDevTV.RTS.UI.MainGameUiLayout.BannerHeight + 16f + 72f) * scale + 24f * scale;
                    float maxY = sh - topReserve;
                    if (sp.y > maxY && sp.y <= sh + 80f * scale)
                    {
                        Vector3 clampedWorld = cam.ScreenToWorldPoint(new Vector3(sp.x, maxY, sp.z));
                        transform.position = clampedWorld;
                    }
                }
            }

            Vector3 dir = transform.position - cam.transform.position;
            if (dir.sqrMagnitude < 0.0001f) return;
            transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }

        // ---- One "?" per deposit cluster (t606u: survey spots overlapping) ----
        // Deposit marks within DeclutterGapHex of a shown mark hide their glyph + ring only.
        // The mark root, click capsule and GroundPoint stay live, so Survey Team snap/hover and
        // clicks still reach every spot. One survey reveals everything within 3 hexes
        // (MainGameResourceFog.SurveyRevealHexRadius), so the whole cluster clears together.
        // Ice marks are never hidden here; a deposit glyph on an ice hex yields to the ice "?".
        public const int DeclutterGapHex = 2;
        const float DeclutterInterval = 0.2f;
        static int declutterFrame = -1;
        static float nextDeclutterAt;
        static readonly System.Collections.Generic.HashSet<TextMeshProUGUI> declutterHidden = new();
        static readonly System.Collections.Generic.List<(MainGameDepositMark mark, TextMeshProUGUI tmp, Vector2Int cell, int prio, int dist)> declutterScratch = new(32);
        static readonly System.Collections.Generic.List<Vector2Int> declutterShown = new(32);
        static readonly System.Collections.Generic.HashSet<Vector2Int> declutterIceCells = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetDeclutterStatics()
        {
            declutterFrame = -1;
            nextDeclutterAt = 0f;
            declutterHidden.Clear();
        }

        /// <summary>Glyphs hidden by de-duplication (playtest probe).</summary>
        public static int DeclutterHiddenCount => declutterHidden.Count;

        static void TickDeclutter()
        {
            if (declutterFrame == Time.frameCount) return;
            declutterFrame = Time.frameCount;
            if (Time.unscaledTime < nextDeclutterAt) return;
            nextDeclutterAt = Time.unscaledTime + DeclutterInterval;
            if (!MainGameController.IsActive) return;
            RunDeclutter();
        }

        public static void RunDeclutter()
        {
            var ctrl = MainGameController.Instance;

            declutterIceCells.Clear();
            var ice = MainGameInteractableIndex.IceClicks;
            for (int i = 0; i < ice.Count; i++)
            {
                var c = ice[i];
                if (c == null || !c.isActiveAndEnabled) continue;
                if (ctrl != null && ctrl.TryGetCell(c.TileIndex, out Vector2Int iceCell))
                    declutterIceCells.Add(iceCell);
            }

            Vector2Int home = default;
            bool hasHome = false;
            if (ctrl != null && ctrl.Colony != null)
            {
                for (int i = 0; i < ctrl.Colony.Board.Tiles.Count; i++)
                {
                    if (ctrl.Colony.Board.At(i).Building != MainGameBuildingId.CommandPost) continue;
                    hasHome = ctrl.TryGetCell(i, out home);
                    break;
                }
            }

            declutterScratch.Clear();
            var marks = MainGameInteractableIndex.DepositMarks;
            for (int i = 0; i < marks.Count; i++)
            {
                var m = marks[i];
                if (m == null || !m.isActiveAndEnabled) continue;
                var q = m.transform.Find("Question");
                var tmp = q != null ? q.GetComponent<TextMeshProUGUI>() : null;
                if (tmp == null || tmp.text != "?") continue;
                if (!tmp.enabled && !declutterHidden.Contains(tmp)) continue;
                Vector2Int cell = ColonyTileGrid.WorldToCell(m.GroundPoint);
                // Minerals leads its cluster: the Deep-Core step asks for a Minerals "?".
                int prio = m.name.Contains("Minerals") ? 0 : 1;
                int dist = hasHome ? ColonyTileGrid.HexDistance(home, cell) : 0;
                declutterScratch.Add((m, tmp, cell, prio, dist));
            }
            declutterScratch.Sort((a, b) =>
            {
                int c = a.prio.CompareTo(b.prio);
                if (c != 0) return c;
                c = a.dist.CompareTo(b.dist);
                if (c != 0) return c;
                c = a.cell.x.CompareTo(b.cell.x);
                return c != 0 ? c : a.cell.y.CompareTo(b.cell.y);
            });

            bool geoscapeScanMode = ctrl != null && ctrl.Colony != null && (ctrl.Colony.TerraformChapterActive || MainGamePrologueGlobe.Active);
            declutterShown.Clear();
            var stillHidden = new System.Collections.Generic.HashSet<TextMeshProUGUI>();
            for (int i = 0; i < declutterScratch.Count; i++)
            {
                var e = declutterScratch[i];
                bool hide = geoscapeScanMode || declutterIceCells.Contains(e.cell);
                if (!hide)
                {
                    for (int k = 0; k < declutterShown.Count; k++)
                    {
                        if (ColonyTileGrid.HexDistance(e.cell, declutterShown[k]) <= DeclutterGapHex) { hide = true; break; }
                    }
                }

                if (hide)
                {
                    if (e.tmp.enabled) { e.tmp.enabled = false; declutterHidden.Add(e.tmp); }
                    if (declutterHidden.Contains(e.tmp)) stillHidden.Add(e.tmp);
                }
                else
                {
                    declutterShown.Add(e.cell);
                    if (declutterHidden.Contains(e.tmp)) e.tmp.enabled = true;
                }
                SetPedestalShown(e.mark.transform, !stillHidden.Contains(e.tmp));
            }

            // Restore any glyph we hid whose mark is gone, revealed or no longer clustered.
            foreach (var tmp in declutterHidden)
            {
                if (tmp == null || stillHidden.Contains(tmp)) continue;
                tmp.enabled = true;
                var root = tmp.transform.parent;
                if (root != null) SetPedestalShown(root, true);
            }
            declutterHidden.Clear();
            foreach (var tmp in stillHidden) declutterHidden.Add(tmp);
        }

        /// <summary>The pink pedestal under a deposit "?" hides with its glyph.</summary>
        static void SetPedestalShown(Transform markRoot, bool shown)
        {
            if (markRoot == null) return;
            var pedestal = markRoot.Find("Pedestal");
            if (pedestal == null) return;
            var r = pedestal.GetComponent<MeshRenderer>();
            if (r != null && r.enabled != shown) r.enabled = shown;
        }

        const string HaloName = "QuestionHalo";
        const string RingName = "QuestionRing";
        // Ring diameter vs the TMP font size. Inner edge clears the "?" glyph so the
        // ring frames it without covering it (the ring draws after the glyph).
        const float RingDiameterPerFont = 1.55f;
        const float PulseSpeed = 2.2f;
        const float PulseAmount = 0.06f;
        static Sprite ringSprite;

        /// <summary>The old ground ring is retired — the ring now frames the glyph itself.</summary>
        static void HideGroundHalo(Transform markRoot)
        {
            if (markRoot == null) return;
            var halo = markRoot.Find(HaloName);
            if (halo != null && halo.gameObject.activeSelf) halo.gameObject.SetActive(false);
        }

        /// <summary>
        /// Bright billboarded ring around every unrevealed "?". Lives inside the
        /// glyph's world canvas, so it turns with it and reads at any camera angle.
        /// UI Image only: no collider, raycastTarget off, Ignore Raycast layer kept.
        /// </summary>
        static void EnsureGlyphRing(Transform question, bool show, float fontSize)
        {
            if (question == null) return;
            var ring = question.Find(RingName);
            if (!show)
            {
                if (ring != null && ring.gameObject.activeSelf) ring.gameObject.SetActive(false);
                return;
            }

            if (ring == null)
            {
                var go = new GameObject(RingName, typeof(RectTransform));
                go.layer = question.gameObject.layer;
                go.transform.SetParent(question, false);
                var img = go.AddComponent<UnityEngine.UI.Image>();
                img.sprite = SharedRingSprite();
                img.raycastTarget = false;
                img.preserveAspect = true;
                img.color = Color.white;
                ring = go.transform;
            }

            var rt = (RectTransform)ring;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, fontSize * 0.04f);
            float d = Mathf.Max(8f, fontSize) * RingDiameterPerFont;
            rt.sizeDelta = new Vector2(d, d);
            ring.localRotation = Quaternion.identity;
            ring.gameObject.SetActive(true);
        }

        void UpdateGlyphRing()
        {
            var root = transform.parent;
            if (root != null) HideGroundHalo(root);
            var tmp = GetComponent<TextMeshProUGUI>();
            bool show = tmp != null && tmp.text == "?" && tmp.enabled;
            var ring = transform.Find(RingName);
            if (!show)
            {
                if (ring != null && ring.gameObject.activeSelf) ring.gameObject.SetActive(false);
                return;
            }
            if (ring == null || !ring.gameObject.activeSelf)
            {
                EnsureGlyphRing(transform, true, tmp.fontSize);
                ring = transform.Find(RingName);
                if (ring == null) return;
            }
            float pulse = 1f + PulseAmount * Mathf.Sin(Time.unscaledTime * PulseSpeed);
            ring.localScale = new Vector3(pulse, pulse, 1f);
        }

        /// <summary>Procedural ring: bright magenta band with dark rims for contrast on sand.</summary>
        static Sprite SharedRingSprite()
        {
            if (ringSprite != null) return ringSprite;
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var band = new Color(1f, 0.4f, 0.95f, 1f);
            var rim = new Color(0.08f, 0.02f, 0.10f, 1f);
            float half = size * 0.5f;
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    Color c = new Color(0f, 0f, 0f, 0f);
                    // rim 0.70-0.76, band 0.76-0.90, rim 0.90-0.97
                    if (r >= 0.70f && r < 0.97f)
                        c = (r >= 0.76f && r < 0.90f) ? band : rim;
                    float edge = Mathf.Min(r - 0.70f, 0.97f - r);
                    if (edge >= 0f && edge < 0.02f) c.a *= edge / 0.02f;
                    px[y * size + x] = c;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            ringSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            ringSprite.name = "QuestionRingSprite";
            return ringSprite;
        }
    }
}