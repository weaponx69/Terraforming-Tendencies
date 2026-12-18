using UnityEngine;
using TMPro;
using UnityEngine.UI;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// Shows placement / play failures as a bright on-screen toast
    /// (and mirrors to the Colony Acts status banner).
    /// </summary>
    public class PlacementErrorUI : MonoBehaviour
    {
        private const float Lifetime = 5f;

        private static PlacementErrorUI instance;

        private Canvas overlayCanvas;
        private RectTransform panelRt;
        private TextMeshProUGUI label;
        private Image panelBg;
        private Button closeButton;
        private float hideAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn()
        {
            if (GameDevTV.RTS.Utilities.TTFastBoot.InBootScene) return; // web fast boot: the Boot title scene runs no game helpers (replayed when MainGame loads)
            if (FindAnyObjectByType<PlacementErrorUI>() != null) return;
            var go = new GameObject("PlacementErrorUI");
            go.AddComponent<PlacementErrorUI>();
            DontDestroyOnLoad(go);
        }

        private void Awake()
        {
            instance = this;
            EnsureUi();
        }

        private void OnEnable()
        {
            ExplorationManager.OnExplorationFailed += HandleFailed;
            ExplorationManager.OnPlacementFailed += HandlePlacementFailed;
        }

        private void OnDisable()
        {
            ExplorationManager.OnExplorationFailed -= HandleFailed;
            ExplorationManager.OnPlacementFailed -= HandlePlacementFailed;
        }

        /// <summary>HGW-195: true while the red placement toast is on screen (the cursor chip hides meanwhile so the reason shows once).</summary>
        public static bool IsShowing => instance != null && instance.panelRt != null && instance.panelRt.gameObject.activeSelf;

        private void Update()
        {
            if (panelRt == null || !panelRt.gameObject.activeSelf) return;
            if (Time.unscaledTime >= hideAt)
                Hide();
        }

        private void HandleFailed(string message) => Show(message, null);

        private void HandlePlacementFailed(string message, Vector3 worldPos) => Show(message, worldPos);

        public static void Show(string message, Vector3? worldPos)
        {
            if (instance == null)
            {
                var go = new GameObject("PlacementErrorUI");
                instance = go.AddComponent<PlacementErrorUI>();
                DontDestroyOnLoad(go);
            }
            instance.ShowInternal(message, worldPos);
        }

        private void ShowInternal(string message, Vector3? worldPos)
        {
            EnsureUi();
            if (label == null || panelRt == null) return;

            label.text = message ?? string.Empty;
            hideAt = Time.unscaledTime + Lifetime;
            panelRt.gameObject.SetActive(true);
            FitPanelToText();
            PositionPanel();
            // HGW-195: no second copy on the Colony Acts status banner; this toast is the one placement error.
        }

        private void Hide()
        {
            if (panelRt != null)
                panelRt.gameObject.SetActive(false);
            hideAt = 0f;
            ColonyActManager.Instance?.ClearStatusBanner();
        }

        /// <summary>HGW-195: size the red box to its wrapped text so nothing spills past the border.</summary>
        private void FitPanelToText()
        {
            if (panelRt == null || label == null) return;
            label.enableAutoSizing = false;
            label.fontSize = 24f;
            label.overflowMode = TextOverflowModes.Overflow;
            float textWidth = panelRt.sizeDelta.x - 16f - 56f;
            Vector2 pref = label.GetPreferredValues(label.text, textWidth, 0f);
            float h = Mathf.Max(72f, pref.y + 28f);
            panelRt.sizeDelta = new Vector2(panelRt.sizeDelta.x, h);
        }

        private void PositionPanel()
        {
            if (panelRt == null) return;
            // HGW-195: upper-middle of the play area, clear of the STEP hint bar and the hand cards.
            panelRt.position = new Vector2(Screen.width * 0.5f, Screen.height * 0.66f);
        }

        private void EnsureUi()
        {
            if (panelRt != null) return;

            var canvasGo = new GameObject("PlacementErrorCanvas");
            canvasGo.transform.SetParent(transform, false);
            overlayCanvas = canvasGo.AddComponent<Canvas>();
            overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            overlayCanvas.sortingOrder = 5000;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var panelGo = new GameObject("PlacementErrorPanel", typeof(RectTransform));
            panelGo.transform.SetParent(canvasGo.transform, false);
            panelRt = panelGo.GetComponent<RectTransform>();
            panelRt.anchorMin = panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.sizeDelta = new Vector2(760f, 110f);

            panelBg = panelGo.AddComponent<Image>();
            panelBg.color = new Color(0.55f, 0.08f, 0.08f, 0.95f);
            panelBg.raycastTarget = false;

            var outline = panelGo.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 0.45f, 0.35f, 0.95f);
            outline.effectDistance = new Vector2(2f, -2f);

            var textGo = new GameObject("Text", typeof(RectTransform));
            textGo.transform.SetParent(panelGo.transform, false);
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(16f, 12f);
            trt.offsetMax = new Vector2(-48f, -12f);

            label = textGo.AddComponent<TextMeshProUGUI>();
            label.alignment = TextAlignmentOptions.Center;
            label.fontSize = 24f;
            label.color = Color.white;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.raycastTarget = false;
            if (TMP_Settings.defaultFontAsset != null)
                label.font = TMP_Settings.defaultFontAsset;

            CreateCloseButton(panelGo.transform);

            panelGo.SetActive(false);
        }

        private void CreateCloseButton(Transform parent)
        {
            var btnGo = new GameObject("CloseButton", typeof(RectTransform));
            btnGo.transform.SetParent(parent, false);
            var brt = btnGo.GetComponent<RectTransform>();
            brt.anchorMin = brt.anchorMax = new Vector2(1f, 1f);
            brt.pivot = new Vector2(1f, 1f);
            brt.sizeDelta = new Vector2(36f, 36f);
            brt.anchoredPosition = new Vector2(-6f, -6f);

            var bg = btnGo.AddComponent<Image>();
            bg.color = new Color(0.15f, 0.05f, 0.05f, 0.92f);
            bg.raycastTarget = true;

            closeButton = btnGo.AddComponent<Button>();
            closeButton.targetGraphic = bg;
            var colors = closeButton.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.85f, 0.8f, 1f);
            colors.pressedColor = new Color(0.85f, 0.7f, 0.65f, 1f);
            closeButton.colors = colors;
            closeButton.onClick.AddListener(Hide);

            var xGo = new GameObject("X", typeof(RectTransform));
            xGo.transform.SetParent(btnGo.transform, false);
            var xrt = xGo.GetComponent<RectTransform>();
            xrt.anchorMin = Vector2.zero;
            xrt.anchorMax = Vector2.one;
            xrt.offsetMin = Vector2.zero;
            xrt.offsetMax = Vector2.zero;

            var xLabel = xGo.AddComponent<TextMeshProUGUI>();
            xLabel.text = "×";
            xLabel.alignment = TextAlignmentOptions.Center;
            xLabel.fontSize = 28f;
            xLabel.fontStyle = FontStyles.Bold;
            xLabel.color = Color.white;
            xLabel.raycastTarget = false;
            if (TMP_Settings.defaultFontAsset != null)
                xLabel.font = TMP_Settings.defaultFontAsset;
        }
    }
}
