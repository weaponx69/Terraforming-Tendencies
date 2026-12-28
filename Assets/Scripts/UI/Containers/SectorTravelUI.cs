using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.Utilities;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI.Containers
{
    /// <summary>
    /// On-screen sector names (clickable) + Q/E prev/next + current sector readout.
    /// Focused sector name shows briefly then fades so it does not block the view.
    /// Q/E buttons dock on the left under Weeks Left so they never cover Colony Acts.
    /// </summary>
    public class SectorTravelUI : MonoBehaviour
    {
        public static SectorTravelUI Instance { get; private set; }

        private const float FocusHoldSeconds = 2f;
        private const float FocusFadeSeconds = 0.75f;

        /// <summary>Right HUD (Colony Acts) width + pad — world chips stay left of this.</summary>
        private const float RightHudReservePx = 500f;

        private readonly List<SectorLabel> labels = new();
        private TextMeshProUGUI currentSectorText;
        private CanvasGroup currentSectorGroup;
        private RectTransform currentSectorRt;
        private RectTransform navPrevRt;
        private RectTransform navNextRt;
        private Canvas overlayCanvas;
        private Camera cam;
        private int lastSectorCount = -1;
        private int displayedFocusIndex = -1;
        private float focusShownAt = -999f;
        private float navCheckAt;
        private bool navShow = true;

        private struct SectorLabel
        {
            public int Index;
            public RectTransform Rect;
            public CanvasGroup Group;
            public TextMeshProUGUI Text;
            public Button Button;
            public Image Background;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn()
        {
            if (GameDevTV.RTS.Utilities.TTFastBoot.InBootScene) return; // web fast boot: the Boot title scene runs no game helpers (replayed when MainGame loads)
            if (FindAnyObjectByType<SectorTravelUI>() != null) return;
            var go = new GameObject("SectorTravelUI");
            go.AddComponent<SectorTravelUI>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            EnsureUi();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void EnsureUi()
        {
            if (overlayCanvas != null)
            {
                LayoutTopSectorChrome();
                return;
            }

            var canvasGo = new GameObject("SectorTravelCanvas");
            canvasGo.transform.SetParent(transform, false);
            overlayCanvas = canvasGo.AddComponent<Canvas>();
            overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Below Acts/hand so sector chrome never paints over Colony Acts text.
            overlayCanvas.sortingOrder = 20;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            TMP_FontAsset font = null;
            foreach (var tmp in Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include))
            {
                if (tmp?.font != null)
                {
                    font = tmp.font;
                    break;
                }
            }

            // Current sector HUD (top-center) — fades after focus change.
            var hudGo = new GameObject("CurrentSector");
            hudGo.transform.SetParent(canvasGo.transform, false);
            currentSectorRt = hudGo.AddComponent<RectTransform>();
            currentSectorRt.anchorMin = new Vector2(0.5f, 1f);
            currentSectorRt.anchorMax = new Vector2(0.5f, 1f);
            currentSectorRt.pivot = new Vector2(0.5f, 1f);
            currentSectorRt.sizeDelta = new Vector2(360f, 42f);
            currentSectorRt.anchoredPosition = new Vector2(0f, -(MainGameUiLayout.BannerHeight + 16f));
            currentSectorGroup = hudGo.AddComponent<CanvasGroup>();
            currentSectorGroup.blocksRaycasts = false;
            currentSectorText = hudGo.AddComponent<TextMeshProUGUI>();
            if (font != null) currentSectorText.font = font;
            currentSectorText.fontSize = 20f;
            currentSectorText.alignment = TextAlignmentOptions.Center;
            currentSectorText.color = new Color(0.75f, 0.9f, 1f, 0.95f);
            currentSectorText.raycastTarget = false;

            // Q/E dock left under Weeks Left — never beside Colony Acts.
            navPrevRt = CreateLeftNavButton(canvasGo.transform, font, "< Q", 18f, () =>
            {
                PlayerInput.Instance?.PageSectors(-1);
            });
            navNextRt = CreateLeftNavButton(canvasGo.transform, font, "E >", 114f, () =>
            {
                PlayerInput.Instance?.PageSectors(1);
            });
            LayoutTopSectorChrome();
        }

        private static RectTransform CreateLeftNavButton(
            Transform parent,
            TMP_FontAsset font,
            string label,
            float x,
            UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject($"Nav_{label}");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(88f, 40f);
            rt.anchoredPosition = new Vector2(x, -230f);
            var img = go.AddComponent<Image>();
            img.color = new Color(0.05f, 0.08f, 0.12f, 0.85f);
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);

            var textGo = new GameObject("Label");
            textGo.transform.SetParent(go.transform, false);
            var textRt = textGo.AddComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = Vector2.zero;
            textRt.offsetMax = Vector2.zero;
            var tmp = textGo.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = label;
            tmp.fontSize = 18f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            return rt;
        }

        private void LayoutTopSectorChrome()
        {
            if (currentSectorRt != null)
                currentSectorRt.anchoredPosition = new Vector2(0f, -(MainGameUiLayout.BannerHeight + 16f));

            if (navPrevRt != null)
            {
                navPrevRt.anchorMin = new Vector2(0f, 1f);
                navPrevRt.anchorMax = new Vector2(0f, 1f);
                navPrevRt.pivot = new Vector2(0f, 1f);
                navPrevRt.anchoredPosition = new Vector2(18f, -(MainGameUiLayout.BannerHeight + 84f));
            }
            if (navNextRt != null)
            {
                navNextRt.anchorMin = new Vector2(0f, 1f);
                navNextRt.anchorMax = new Vector2(0f, 1f);
                navNextRt.pivot = new Vector2(0f, 1f);
                navNextRt.anchoredPosition = new Vector2(114f, -(MainGameUiLayout.BannerHeight + 84f));
            }
        }

        private void LateUpdate()
        {
            EnsureUi();
            bool hideForInterior = GameDevTV.RTS.MainGame.MainGameSpectate.IsActive
                || GameDevTV.RTS.MainGame.MainGameStarshipInterior.IsOpen
                || GameDevTV.RTS.UI.BuildingInteriorView.IsOpen;
            if (overlayCanvas != null && overlayCanvas.enabled == hideForInterior)
                overlayCanvas.enabled = !hideForInterior;
            if (hideForInterior) return;
            if (cam == null) cam = Camera.main;
            LayoutTopSectorChrome();
            UpdateNavVisibility();
            RebuildLabelsIfNeeded();
            UpdateFocusFade();
            UpdateLabelPositions();
            UpdateCurrentSectorReadout();
            CullWorldLabelsOverActs();
        }

        /// <summary>
        /// t559u declutter: in the colony game the Q / E buttons only show once the player has camps in 2+ sectors
        /// (nothing to switch between before that). The Q / E keys keep working either way.
        /// </summary>
        private void UpdateNavVisibility()
        {
            if (Time.unscaledTime >= navCheckAt)
            {
                navCheckAt = Time.unscaledTime + 0.5f;
                navShow = !GameDevTV.RTS.MainGame.MainGameController.IsActive || CountSectorsWithCamp(2) >= 2;
            }
            if (navPrevRt != null && navPrevRt.gameObject.activeSelf != navShow) navPrevRt.gameObject.SetActive(navShow);
            if (navNextRt != null && navNextRt.gameObject.activeSelf != navShow) navNextRt.gameObject.SetActive(navShow);
        }

        /// <summary>Sectors holding a player Command Post, counting up to <paramref name="stopAt"/>.</summary>
        public static int CountSectorsWithCamp(int stopAt = int.MaxValue)
        {
            var sm = SectorManager.Instance;
            if (sm?.Sectors == null) return 0;
            int n = 0;
            foreach (var s in sm.Sectors)
                if (SectorColonization.SectorHasCommandPost(s) && ++n >= stopAt) break;
            return n;
        }

        private void RebuildLabelsIfNeeded()
        {
            var sm = SectorManager.Instance;
            int count = sm?.Sectors?.Count ?? 0;
            if (count == lastSectorCount && labels.Count == count) return;
            lastSectorCount = count;

            foreach (var label in labels)
            {
                if (label.Rect != null) Destroy(label.Rect.gameObject);
            }
            labels.Clear();
            if (count <= 0 || overlayCanvas == null) return;

            TMP_FontAsset font = currentSectorText != null ? currentSectorText.font : null;
            for (int i = 0; i < count; i++)
            {
                int index = i;
                var go = new GameObject($"SectorLabel_{i}");
                go.transform.SetParent(overlayCanvas.transform, false);
                var rt = go.AddComponent<RectTransform>();
                rt.sizeDelta = new Vector2(220f, 36f);
                var group = go.AddComponent<CanvasGroup>();
                var img = go.AddComponent<Image>();
                img.color = new Color(0.04f, 0.06f, 0.1f, 0.72f);
                var btn = go.AddComponent<Button>();
                btn.targetGraphic = img;
                btn.onClick.AddListener(() => SectorColonization.FocusCameraOnSector(index));

                var textGo = new GameObject("Text");
                textGo.transform.SetParent(go.transform, false);
                var textRt = textGo.AddComponent<RectTransform>();
                textRt.anchorMin = Vector2.zero;
                textRt.anchorMax = Vector2.one;
                textRt.offsetMin = new Vector2(6f, 2f);
                textRt.offsetMax = new Vector2(-6f, -2f);
                var tmp = textGo.AddComponent<TextMeshProUGUI>();
                if (font != null) tmp.font = font;
                tmp.fontSize = 18f;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = new Color(0.85f, 0.92f, 1f, 1f);
                tmp.raycastTarget = false;
                tmp.text = SectorColonization.GetSectorDisplayName(index);

                labels.Add(new SectorLabel
                {
                    Index = index,
                    Rect = rt,
                    Group = group,
                    Text = tmp,
                    Button = btn,
                    Background = img
                });
            }
        }

        private void UpdateFocusFade()
        {
            int focus = ResolveFocusSectorIndex();
            if (focus != displayedFocusIndex)
            {
                displayedFocusIndex = focus;
                focusShownAt = Time.unscaledTime;
            }

            float age = Time.unscaledTime - focusShownAt;
            float alpha;
            if (age <= FocusHoldSeconds)
                alpha = 1f;
            else if (age >= FocusHoldSeconds + FocusFadeSeconds)
                alpha = 0f;
            else
                alpha = 1f - ((age - FocusHoldSeconds) / FocusFadeSeconds);

            if (currentSectorGroup != null)
                currentSectorGroup.alpha = alpha;

            for (int i = 0; i < labels.Count; i++)
            {
                var label = labels[i];
                if (label.Group == null) continue;
                bool isFocus = label.Index == displayedFocusIndex;
                float a = isFocus ? alpha : 0.55f;
                label.Group.alpha = a;
                label.Group.blocksRaycasts = a > 0.05f;
                label.Group.interactable = a > 0.05f;
            }
        }

        /// <summary>Call when Q/E or minimap jumps to a sector so the name shows then fades.</summary>
        public void NotifySectorFocused(int sectorIndex)
        {
            if (sectorIndex < 0) return;
            displayedFocusIndex = sectorIndex;
            focusShownAt = Time.unscaledTime;
            if (currentSectorGroup != null) currentSectorGroup.alpha = 1f;
        }

        private static int ResolveFocusSectorIndex()
        {
            var sm = SectorManager.Instance;
            if (sm?.Sectors == null || sm.Sectors.Count == 0) return -1;

            var nearest = sm.GetNearestSector(PlayerInput.GetCameraFocusPosition());
            if (nearest == null) return 0;
            return Mathf.Max(0, sm.Sectors.IndexOf(nearest));
        }

        private void UpdateLabelPositions()
        {
            if (cam == null || labels.Count == 0) return;
            if (GameDevTV.RTS.MainGame.MainGameSpectate.IsInsideEnclosedInterior)
            {
                for (int i = 0; i < labels.Count; i++)
                    if (labels[i].Rect != null && labels[i].Rect.gameObject.activeSelf)
                        labels[i].Rect.gameObject.SetActive(false);
                return;
            }
            var sm = SectorManager.Instance;
            if (sm?.Sectors == null) return;

            for (int i = 0; i < labels.Count; i++)
            {
                var label = labels[i];
                if (label.Index >= sm.Sectors.Count || label.Rect == null) continue;
                var sector = sm.Sectors[label.Index];
                if (sector == null) continue;

                Vector3 world = sector.Center + Vector3.up * 8f;
                if (SectorColonization.TryGetCommandPostFocusPosition(sector, out Vector3 focus))
                    world = focus + Vector3.up * 8f;

                Vector3 screen = cam.WorldToScreenPoint(world);
                bool inActsColumn = IsInActsColumn(screen);
                // 2026-12-19 UI fix: sector chips that project into the top banner / camera teach bar showed through
                // that translucent strip, over the TIME line and beside "Coming up", and over each other. Hide them there.
                bool inTopHud = IsInTopHudStrip(screen, label.Rect);
                bool visible = screen.z > 0f
                    && screen.x > -40f && screen.x < Screen.width + 40f
                    && screen.y > -40f && screen.y < Screen.height + 40f
                    && !inActsColumn
                    && !inTopHud;
                label.Rect.gameObject.SetActive(visible);
                if (!visible) continue;

                label.Rect.position = screen;
                if (label.Text != null)
                    label.Text.text = SectorColonization.GetSectorDisplayName(label.Index);
            }
        }

        private readonly HashSet<TextMeshPro> mutedWorldLabels = new();

        /// <summary>
        /// Hide floating world TMP (nexus / feature names) when they project over Colony Acts.
        /// </summary>
        private void CullWorldLabelsOverActs()
        {
            if (cam == null) return;
            bool hideIndoor = GameDevTV.RTS.MainGame.MainGameSpectate.IsInsideEnclosedInterior;

            var stillMuted = new HashSet<TextMeshPro>();
            foreach (var tmp in Object.FindObjectsByType<TextMeshPro>(FindObjectsInactive.Exclude))
            {
                if (tmp == null) continue;
                bool isDeposit = tmp.gameObject.name == "DepositLabel";
                Transform root = tmp.transform;
                if (!isDeposit)
                {
                    while (root.parent != null
                           && !root.name.StartsWith("QuestionMark_", System.StringComparison.Ordinal))
                        root = root.parent;
                    if (!root.name.StartsWith("QuestionMark_", System.StringComparison.Ordinal))
                        continue;
                }

                bool shouldMute = hideIndoor;
                if (!shouldMute && !isDeposit)
                {
                    Vector3 screen = cam.WorldToScreenPoint(root.position);
                    shouldMute = screen.z > 0f && IsInActsColumn(screen);
                }
                if (shouldMute)
                {
                    if (tmp.enabled || mutedWorldLabels.Contains(tmp))
                    {
                        if (tmp.enabled) tmp.enabled = false;
                        mutedWorldLabels.Add(tmp);
                        stillMuted.Add(tmp);
                    }
                }
            }

            // Restore labels that moved clear of the Acts column.
            mutedWorldLabels.RemoveWhere(tmp =>
            {
                if (tmp == null) return true;
                if (stillMuted.Contains(tmp)) return false;
                tmp.enabled = true;
                return true;
            });
        }

        /// <summary>True when a sector chip overlaps the top HUD strip: banner (8 + BannerHeight) plus the camera teach bar (16 + 52) and a small gap.</summary>
        private bool IsInTopHudStrip(Vector3 screen, RectTransform rect)
        {
            const float refW = 1920f, refH = 1080f;
            float scale = Mathf.Pow(Screen.width / refW, 0.5f) * Mathf.Pow(Screen.height / refH, 0.5f);
            float strip = (MainGameUiLayout.BannerHeight + 8f + 16f + 52f + 6f) * scale;
            float halfH = (rect != null ? rect.rect.height * 0.5f : 18f) * scale;
            return screen.y + halfH > Screen.height - strip;
        }

        private static bool IsInActsColumn(Vector3 screen)
        {
            return screen.x >= Screen.width - RightHudReservePx
                && screen.y >= Screen.height * 0.25f;
        }

        private void UpdateCurrentSectorReadout()
        {
            if (currentSectorText == null) return;
            var sm = SectorManager.Instance;
            if (sm?.Sectors == null || sm.Sectors.Count == 0)
            {
                currentSectorText.text = string.Empty;
                return;
            }

            int idx = displayedFocusIndex >= 0 ? displayedFocusIndex : 0;
            currentSectorText.text = SectorColonization.GetSectorDisplayName(idx) + (navShow ? "   <size=70%>(Q / E)</size>" : "");
        }
    }
}
