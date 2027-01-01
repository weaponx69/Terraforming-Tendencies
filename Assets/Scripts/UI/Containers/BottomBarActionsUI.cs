using GameDevTV.RTS.Commands;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.EventBus;
using GameDevTV.RTS.Events;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.UI;
using GameDevTV.RTS.UI.Components;
using GameDevTV.RTS.Units;
using GameDevTV.RTS.Utilities;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI.Containers
{
    /// <summary>
    /// Bottom-left card hand. Cards keep a fixed playing-card size.
    /// When there are more cards than fit (~5), the strip scrolls horizontally
    /// with the mouse wheel (and trackpad horizontal scroll).
    /// </summary>
    public class BottomBarActionsUI : MonoBehaviour
    {
        [Header("Button Wiring")]
        [SerializeField] private UIActionButton[] actionButtons;

        [Header("Card Layout")]
        [SerializeField] private Vector2 cardSize = new Vector2(196f, 286f);
        [SerializeField] private float cardSpacing = 14f;
        [SerializeField] private float bottomMargin = 16f;
        [SerializeField] private float leftMargin = 16f;
        [SerializeField] private int visibleCardCount = 5;
        // Cards advanced per mouse-wheel notch (Linux trackpads often send tiny deltas).
        [SerializeField] private float scrollCardsPerNotch = 2.5f;

        private bool isBuilt;
        private Owner owner = Owner.Player1;
        private float scrollOffset;
        private int lastHandFingerprint = int.MinValue;
        private int lastHandCount = -1;
        private float contentWidth;
        private float viewportWidth;
        private RectTransform cardsRt;
        private RectTransform containerRt;
        private Image dockImage;
        private Color dockIdleColor = new Color(0.04f, 0.07f, 0.12f, 0.40f);
        private Color dockHoverColor = new Color(0.20f, 0.55f, 0.85f, 0.62f);
        private static readonly List<RaycastResult> UiRaycastHits = new List<RaycastResult>(16);
        private static BottomBarActionsUI instance;

        /// <summary>True while the pointer is over the hand strip (camera zoom should yield the wheel).</summary>
        public static bool IsPointerOverHandStrip =>
            instance != null && instance.isBuilt && instance.IsPointerOverHand();

        /// <summary>The strip actually has cards past the viewport, so the wheel should scroll it instead of the camera.</summary>
        public static bool HandWantsWheel =>
            IsPointerOverHandStrip && instance.contentWidth > instance.viewportWidth + 0.5f;

        /// <summary>Screen point (Unity, bottom-left origin) for an enabled hand card.</summary>
        public static bool TryGetHandCardScreenPoint(string nameContains, out Vector2 screenBottomLeft)
        {
            screenBottomLeft = default;
            if (instance == null || string.IsNullOrEmpty(nameContains)) return false;
            return instance.TryGetHandCardScreenPointImpl(nameContains, out screenBottomLeft);
        }

        bool TryGetHandCardScreenPointImpl(string nameContains, out Vector2 screenBottomLeft)
        {
            screenBottomLeft = default;
            if (actionButtons == null) return false;
            var deck = CardDeckController.Instance;
            if (deck == null) return false;

            for (int i = 0; i < actionButtons.Length; i++)
            {
                var slot = actionButtons[i];
                if (slot == null || !slot.IsActive) continue;
                int handIndex = slot.HandIndexForPlaythrough;
                if (handIndex < 0 || handIndex >= deck.Hand.Count) continue;
                var card = deck.Hand[handIndex];
                if (card == null || card.cardName == null) continue;
                if (card.cardName.IndexOf(nameContains, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                var rt = slot.GetComponent<RectTransform>();
                return UiPlaythroughUtil.TryScreenCenter(rt, out screenBottomLeft);
            }
            return false;
        }

        private void OnEnable()
        {
            instance = this;
            if (!Application.isPlaying) return;
            Bus<UnitSelectedEvent>.OnEvent[owner] += HandleRefresh;
            Bus<UnitDeselectedEvent>.OnEvent[owner] += HandleRefresh;
            Bus<UnitDeathEvent>.OnEvent[owner] += HandleRefresh;
            Bus<BuildingDeathEvent>.OnEvent[owner] += HandleRefresh;
            Bus<BuildingSpawnEvent>.OnEvent[owner] += HandleRefresh;
            Bus<UpgradeResearchedEvent>.OnEvent[owner] += HandleRefresh;
            CardDeckController.OnHandChanged += HandleHandChanged;
            SectorManager.OnActiveSectorChanged += HandleFocusedSectorChanged;
        }

        private void OnDisable()
        {
            if (instance == this) instance = null;
            if (!Application.isPlaying) return;
            Bus<UnitSelectedEvent>.OnEvent[owner] -= HandleRefresh;
            Bus<UnitDeselectedEvent>.OnEvent[owner] -= HandleRefresh;
            Bus<UnitDeathEvent>.OnEvent[owner] -= HandleRefresh;
            Bus<BuildingDeathEvent>.OnEvent[owner] -= HandleRefresh;
            Bus<BuildingSpawnEvent>.OnEvent[owner] -= HandleRefresh;
            Bus<UpgradeResearchedEvent>.OnEvent[owner] -= HandleRefresh;
            CardDeckController.OnHandChanged -= HandleHandChanged;
            SectorManager.OnActiveSectorChanged -= HandleFocusedSectorChanged;
            if (instance == this) instance = null;
        }

        private void Awake()
        {
            instance = this;
            cardsRt = transform as RectTransform;
            if (cardsRt == null)
            {
                Debug.LogError("[BottomBarActionsUI] Needs a RectTransform.", this);
                return;
            }

            if (actionButtons == null || actionButtons.Length == 0)
                actionButtons = GetComponentsInChildren<UIActionButton>(true);

            if (actionButtons == null || actionButtons.Length == 0)
            {
                Debug.LogError("[BottomBarActionsUI] No action buttons found.", this);
                return;
            }

            UndoBrokenScrollHierarchy();
            HideChromeBackground();
            if (scrollCardsPerNotch < 1.5f) scrollCardsPerNotch = 2.5f;
            ApplyPlayingCardLayout();

            isBuilt = true;
            gameObject.SetActive(true);
            RefreshBar();
            Debug.Log($"[BottomBarActionsUI] Hand visible ({actionButtons.Length} slots).");
        }

        private void Start() => RefreshBar();

        /// <summary>
        /// Previous broken ScrollRect pass reparented buttons under HandContent.
        /// Put them back as direct children of this bar.
        /// </summary>
        private void UndoBrokenScrollHierarchy()
        {
            // Destroy leftover ScrollRect — we scroll by offsetting the content strip.
            var sr = GetComponent<ScrollRect>();
            if (sr != null) Destroy(sr);

            Transform leftoverVp = transform.Find("HandViewport");
            if (leftoverVp != null)
            {
                // Rescue any buttons nested under the viewport/content.
                foreach (var btn in leftoverVp.GetComponentsInChildren<UIActionButton>(true))
                {
                    if (btn != null) btn.transform.SetParent(transform, false);
                }
                Destroy(leftoverVp.gameObject);
            }

            // Also rescue buttons that may sit under a sibling HandContent.
            foreach (var btn in GetComponentsInChildren<UIActionButton>(true))
            {
                if (btn != null && btn.transform.parent != transform)
                    btn.transform.SetParent(transform, false);
            }

            // Refresh wired array from current children order if needed.
            if (actionButtons == null || actionButtons.Length == 0
                || actionButtons[0] == null || actionButtons[0].transform.parent != transform)
            {
                actionButtons = GetComponentsInChildren<UIActionButton>(true);
            }
        }

        static void CardFaceSize(out float width, out float height)
        {
            if (MainGameController.IsActive)
            {
                width = MainGameUiLayout.CardWidth;
                height = MainGameUiLayout.CardHeight;
            }
            else
            {
                width = 196f;
                height = 286f;
            }
        }

        float HandCardSpacing() =>
            MainGameController.IsActive ? MainGameUiLayout.CardSpacing : cardSpacing;

        private void ApplyPlayingCardLayout()
        {
            CardFaceSize(out float width, out float height);
            float gap = HandCardSpacing();

            containerRt = transform.parent as RectTransform;
            if (containerRt == null) containerRt = cardsRt;

            // Dock container bottom-left with a fixed viewport size (scroll if more cards).
            int padL = 6, padR = 6, padT = 4, padB = 4;
            viewportWidth = visibleCardCount * width
                + Mathf.Max(0, visibleCardCount - 1) * gap
                + padL + padR;
            float viewportHeight = height + padT + padB;

            containerRt.anchorMin = new Vector2(0f, 0f);
            containerRt.anchorMax = new Vector2(0f, 0f);
            containerRt.pivot = new Vector2(0f, 0f);
            containerRt.anchoredPosition = new Vector2(leftMargin, EffectiveBottomMargin());
            containerRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, viewportWidth);
            containerRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, viewportHeight);
            containerRt.SetAsLastSibling();
            containerRt.localScale = Vector3.one;

            // Mask so off-screen cards are clipped.
            if (containerRt.GetComponent<RectMask2D>() == null)
                containerRt.gameObject.AddComponent<RectMask2D>();
            dockImage = containerRt.GetComponent<Image>();
            if (dockImage == null) dockImage = containerRt.gameObject.AddComponent<Image>();
            dockImage.color = dockIdleColor;
            dockImage.raycastTarget = true; // needed so scroll wheel / hover hit the hand
            dockImage.enabled = true;

            // This bar fills the dock; we slide it horizontally for scrolling.
            cardsRt.anchorMin = new Vector2(0f, 0f);
            cardsRt.anchorMax = new Vector2(0f, 1f);
            cardsRt.pivot = new Vector2(0f, 0.5f);
            cardsRt.offsetMin = new Vector2(0f, 0f);
            cardsRt.offsetMax = new Vector2(0f, 0f);
            cardsRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, viewportHeight);
            // Do not zero X here — preserve scroll; FitLayout re-applies scrollOffset.
            cardsRt.anchoredPosition = new Vector2(scrollOffset, 0f);
            cardsRt.localScale = Vector3.one;

            var hlg = GetComponent<HorizontalLayoutGroup>();
            if (hlg == null) hlg = gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.enabled = true;
            hlg.spacing = gap;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            hlg.padding = new RectOffset(padL, padR, padT, padB);

            var parentHlg = containerRt.GetComponent<HorizontalLayoutGroup>();
            if (parentHlg != null && containerRt != cardsRt) parentHlg.enabled = false;

            foreach (var slot in actionButtons)
            {
                if (slot == null) continue;
                var rt = slot.transform as RectTransform;
                if (rt == null) continue;
                if (rt.parent != transform) rt.SetParent(transform, false);
                rt.localScale = Vector3.one;
                rt.anchorMin = new Vector2(0f, 0.5f);
                rt.anchorMax = new Vector2(0f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(width, height);
                rt.gameObject.SetActive(true);

                var le = slot.GetComponent<LayoutElement>();
                if (le == null) le = slot.gameObject.AddComponent<LayoutElement>();
                le.preferredWidth = width;
                le.preferredHeight = height;
                le.minWidth = width;
                le.minHeight = height;
                le.flexibleWidth = 0f;
                le.flexibleHeight = 0f;
                le.ignoreLayout = false;

                Transform icon = slot.transform.Find("Icon");
                if (icon is RectTransform iconRt)
                {
                    iconRt.anchorMin = new Vector2(0.10f, 0.34f);
                    iconRt.anchorMax = new Vector2(0.90f, 0.68f);
                    iconRt.offsetMin = Vector2.zero;
                    iconRt.offsetMax = Vector2.zero;
                }
            }

            FitLayoutToActiveCards();
        }

        private void FitLayoutToActiveCards()
        {
            if (containerRt == null || cardsRt == null || actionButtons == null) return;

            CardFaceSize(out float width, out float height);
            var hlg = GetComponent<HorizontalLayoutGroup>();
            int leftPad = hlg != null ? hlg.padding.left : 8;
            int rightPad = hlg != null ? hlg.padding.right : 8;
            int topPad = hlg != null ? hlg.padding.top : 6;
            int bottomPad = hlg != null ? hlg.padding.bottom : 6;

            int activeSlots = 0;
            foreach (var slot in actionButtons)
            {
                if (slot == null) continue;
                bool active = slot.IsActive;
                var le = slot.GetComponent<LayoutElement>();
                if (le == null) le = slot.gameObject.AddComponent<LayoutElement>();
                le.ignoreLayout = !active;
                if (!active) continue;

                activeSlots++;
                le.preferredWidth = width;
                le.preferredHeight = height;
                le.minWidth = width;
                le.minHeight = height;
            }

            float gap = HandCardSpacing();
            contentWidth = activeSlots <= 0
                ? leftPad + rightPad
                : activeSlots * width
                  + Mathf.Max(0, activeSlots - 1) * gap
                  + leftPad + rightPad;

            viewportWidth = Mathf.Min(
                contentWidth,
                visibleCardCount * width
                + Mathf.Max(0, visibleCardCount - 1) * gap
                + leftPad + rightPad);

            float viewportHeight = height + topPad + bottomPad;
            containerRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, viewportWidth);
            containerRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, viewportHeight);
            containerRt.anchorMin = new Vector2(0f, 0f);
            containerRt.anchorMax = new Vector2(0f, 0f);
            containerRt.pivot = new Vector2(0f, 0f);
            containerRt.anchoredPosition = new Vector2(leftMargin, EffectiveBottomMargin());

            cardsRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, contentWidth);
            cardsRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, viewportHeight);
            ClampScroll();
            ApplyScrollOffset();

            LayoutRebuilder.ForceRebuildLayoutImmediate(cardsRt);
            // Layout rebuild can clobber the strip position — re-apply after.
            ApplyScrollOffset();
        }

        /// <summary>Slide the hand dock down/up with the auto-hide timeline every frame (t1484u).</summary>
        void FollowBottomDock()
        {
            if (!MainGameController.IsActive) return;
            if (containerRt == null) containerRt = transform.parent as RectTransform;
            if (containerRt == null) return;
            float y = EffectiveBottomMargin();
            if (!Mathf.Approximately(containerRt.anchoredPosition.y, y))
                containerRt.anchoredPosition = new Vector2(containerRt.anchoredPosition.x, y);
        }

        float EffectiveBottomMargin()
        {
            // t1484u: cards follow the live auto-hide timeline height and sit above the DO THIS bar under them.
            if (MainGameController.IsActive)
                return MainGameUiLayout.LiveCardBottomMargin;
            return bottomMargin;
        }

        private void ClampScroll()
        {
            float minOffset = Mathf.Min(0f, viewportWidth - contentWidth);
            scrollOffset = Mathf.Clamp(scrollOffset, minOffset, 0f);
        }

        private void ApplyScrollOffset()
        {
            if (cardsRt == null) return;
            cardsRt.anchoredPosition = new Vector2(scrollOffset, 0f);
        }

        private void HideChromeBackground()
        {
            // Do NOT clear the container dock Image — it must receive scroll/raycasts.
            ClearBackgroundImage(GetComponent<Image>());
        }

        private static void ClearBackgroundImage(Image image)
        {
            if (image == null) return;
            Color c = image.color;
            c.a = 0f;
            image.color = c;
            image.raycastTarget = false;
            image.enabled = false;
        }

        private void Update()
        {
            if (!Application.isPlaying) return;

            UpdateDockHoverGlow();

            if (BuildingSiteSelectionController.IsSelecting) return;

            // t562u: no card-strip scrolling (or wheel stealing) while the 3D Starship is open.
            if (!ShipHudDeclutter.Active) HandleMouseWheelScroll();

            // Only rebuild when the hand actually changes — polling was fighting scroll
            // and recreating ScriptableObjects every half-second.
            int handPoll = GameDevTV.RTS.MainGame.MainGameController.IsActive ? 15 : 30;
            if (Time.frameCount % handPoll == 0 && HandFingerprintChanged())
                RefreshBar();
            else
                RefreshPickedCards();
        }

        private CanvasGroup modalHideGroup;

        private void LateUpdate()
        {
            if (!Application.isPlaying) return;
            bool hideForOverlay = MainGameHUD.UpgradeScreenOpen
                || GameDevTV.RTS.MainGame.MainGameMilestoneCutsceneUI.IsOpen
                || PauseMenuUI.IsOpen;
            if (containerRt != null)
            {
                if (modalHideGroup == null)
                {
                    modalHideGroup = containerRt.GetComponent<CanvasGroup>();
                    if (modalHideGroup == null) modalHideGroup = containerRt.gameObject.AddComponent<CanvasGroup>();
                }
                float wantAlpha = hideForOverlay ? 0f : 1f;
                if (!Mathf.Approximately(modalHideGroup.alpha, wantAlpha))
                {
                    modalHideGroup.alpha = wantAlpha;
                    modalHideGroup.blocksRaycasts = !hideForOverlay;
                    modalHideGroup.interactable = !hideForOverlay;
                }
            }
            // Keep scroll sticky if any layout pass moved the strip this frame.
            ApplyScrollOffset();
            FollowBottomDock();
            TryRevealRequestedCard();
            UpdateMoreCardIndicators();
        }

        // ── Scroll the card the current objective asks for into view (UI only) ──
        private static string requestedRevealKey = "";
        private string revealedKey = "";
        private int revealedFingerprint = int.MinValue;

        /// <summary>HUD: the hint/objective now wants this card (substring of the card name). "" = none.</summary>
        public static void RequestRevealCard(string cardNameContains)
        {
            requestedRevealKey = cardNameContains ?? "";
        }

        void TryRevealRequestedCard()
        {
            if (!MainGameController.IsActive || actionButtons == null || cardsRt == null) return;
            string key = requestedRevealKey;
            if (string.IsNullOrEmpty(key)) { revealedKey = ""; return; }
            // Only once per request (or when the hand changes) so the player's own scrolling wins.
            if (key == revealedKey && revealedFingerprint == lastHandFingerprint) return;
            if (GameDevTV.RTS.Player.PlayerInput.PickedHandIndex >= 0
                || GameDevTV.RTS.Player.PlayerInput.PlacementGhostActive)
                return;
            var deck = CardDeckController.Instance;
            if (deck == null) return;

            CardFaceSize(out float width, out _);
            var hlg = GetComponent<HorizontalLayoutGroup>();
            int padL = hlg != null ? hlg.padding.left : 6;
            int padR = hlg != null ? hlg.padding.right : 6;
            float step = HandCardStep();
            int order = 0;
            int found = -1;
            for (int i = 0; i < actionButtons.Length; i++)
            {
                var slot = actionButtons[i];
                if (slot == null || !slot.IsActive) continue;
                int handIndex = slot.HandIndexForPlaythrough;
                if (handIndex >= 0 && handIndex < deck.Hand.Count)
                {
                    var card = deck.Hand[handIndex];
                    if (card != null && card.cardName != null
                        && card.cardName.IndexOf(key, System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        found = order;
                        break;
                    }
                }
                order++;
            }
            if (found < 0) return; // not in the hand yet — try again next frame

            float left = padL + found * step;
            float right = left + width;
            float viewLeft = -scrollOffset;
            float viewRight = viewLeft + viewportWidth;
            if (left < viewLeft) scrollOffset = -(left - padL);
            else if (right > viewRight) scrollOffset = -(right + padR - viewportWidth);
            ClampScroll();
            ApplyScrollOffset();
            revealedKey = key;
            revealedFingerprint = lastHandFingerprint;
        }

        // ── "More cards" arrows (UI only; hand size rules unchanged) ─────────────
        private Button moreRightButton;
        private Button moreLeftButton;
        private TMPro.TextMeshProUGUI moreRightLabel;
        private TMPro.TextMeshProUGUI moreLeftLabel;

        float HandCardStep()
        {
            CardFaceSize(out float width, out _);
            return width + HandCardSpacing();
        }

        void ScrollHandByCards(int cards)
        {
            scrollOffset -= cards * HandCardStep();
            ClampScroll();
            ApplyScrollOffset();
        }

        Button MakeMoreButton(Transform parent, string name, int dir, out TMPro.TextMeshProUGUI label)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = new Color(0.95f, 0.78f, 0.18f, 0.95f);
            img.raycastTarget = true;
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => ScrollHandByCards(dir));
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(go.transform, false);
            label = labelGo.AddComponent<TMPro.TextMeshProUGUI>();
            label.alignment = TMPro.TextAlignmentOptions.Center;
            label.fontSize = 18f;
            label.fontStyle = TMPro.FontStyles.Bold;
            label.color = new Color(0.08f, 0.06f, 0.02f, 1f);
            label.raycastTarget = false;
            label.textWrappingMode = TMPro.TextWrappingModes.Normal;
            var lrt = label.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(2f, 2f);
            lrt.offsetMax = new Vector2(-2f, -2f);
            go.SetActive(false);
            return btn;
        }

        void UpdateMoreCardIndicators()
        {
            if (containerRt == null || cardsRt == null) return;
            var parent = containerRt.parent;
            if (parent == null) return;
            if (moreRightButton == null)
                moreRightButton = MakeMoreButton(parent, "HandMoreRight", 1, out moreRightLabel);
            if (moreLeftButton == null)
                moreLeftButton = MakeMoreButton(parent, "HandMoreLeft", -1, out moreLeftLabel);

            float step = Mathf.Max(1f, HandCardStep());
            float hiddenRightPx = contentWidth - viewportWidth + scrollOffset;
            float hiddenLeftPx = -scrollOffset;
            int right = hiddenRightPx > 4f ? Mathf.CeilToInt((hiddenRightPx - 4f) / step) : 0;
            int left = hiddenLeftPx > 4f ? Mathf.CeilToInt((hiddenLeftPx - 4f) / step) : 0;

            float x = leftMargin + viewportWidth + 6f;
            float y = EffectiveBottomMargin();
            float h = containerRt.rect.height;
            const float w = 64f;
            bool both = right > 0 && left > 0;
            float bh = both ? (h - 6f) * 0.5f : h;

            // t562u: the More/Back arrows sit beside the dock, not in it; keep them off while inside the Starship.
            if (ShipHudDeclutter.Active) { right = 0; left = 0; }
            PlaceMore(moreRightButton, moreRightLabel, right > 0,
                new Vector2(x, both ? y + bh + 6f : y), new Vector2(w, bh), $"+{right}\nmore\n>>");
            PlaceMore(moreLeftButton, moreLeftLabel, left > 0,
                new Vector2(x, y), new Vector2(w, bh), $"<<\n+{left}\nback");
        }

        static void PlaceMore(Button b, TMPro.TextMeshProUGUI label, bool show, Vector2 pos, Vector2 size, string text)
        {
            if (b == null) return;
            if (b.gameObject.activeSelf != show) b.gameObject.SetActive(show);
            if (!show) return;
            var rt = (RectTransform)b.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            rt.SetAsLastSibling();
            if (label != null && label.text != text) label.text = text;
        }

        private void RefreshPickedCards()
        {
            if (actionButtons == null) return;
            int picked = GameDevTV.RTS.Player.PlayerInput.PickedHandIndex;
            bool surveyLive = MainGameDroneScan.Instance != null
                && !MainGameDroneScan.Instance.IsFlying
                && (MainGameDroneScan.Instance.AwaitingMarkPick
                    || MainGameDroneScan.Instance.ScanMode);
            for (int i = 0; i < actionButtons.Length; i++)
            {
                var slot = actionButtons[i];
                if (slot == null) continue;
                slot.RefreshPicked(picked, surveyLive);
            }
        }

        private void UpdateDockHoverGlow()
        {
            if (dockImage == null) return;
            Color target = IsPointerOverHand() ? dockHoverColor : dockIdleColor;
            dockImage.color = Color.Lerp(dockImage.color, target, Time.unscaledDeltaTime * 12f);
        }

        private void HandleMouseWheelScroll()
        {
            if (Mouse.current == null || containerRt == null) return;
            if (contentWidth <= viewportWidth + 0.5f) return;
            if (!IsPointerOverHand()) return;

            Vector2 scroll = Mouse.current.scroll.ReadValue();
            // Prefer vertical wheel; fall back to horizontal trackpad axis.
            float delta = Mathf.Abs(scroll.y) >= Mathf.Abs(scroll.x) ? scroll.y : scroll.x;
            if (Mathf.Abs(delta) < 0.01f) return;

            // Mouse wheels ≈ ±120 per notch. Trackpads send smaller values — scale
            // them gently instead of forcing a full notch (that caused jumpy snaps).
            float notches = Mathf.Abs(delta) >= 20f
                ? delta / 120f
                : delta / 40f;

            float cardStep = cardSize.x + cardSpacing;
            scrollOffset += notches * cardStep * scrollCardsPerNotch;
            ClampScroll();
            ApplyScrollOffset();
        }

        private bool IsPointerOverHand()
        {
            if (containerRt == null || Mouse.current == null) return false;
            if (!containerRt.gameObject.activeInHierarchy) return false;

            Vector2 screen = Mouse.current.position.ReadValue();

            Camera eventCam = null;
            var canvas = containerRt.GetComponentInParent<Canvas>();
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                eventCam = canvas.worldCamera;

            // Only the visible clipped dock viewport (containerRt) owns the pointer and wheel.
            // Testing the unclipped content strip (cardsRt) matched empty ground across the bottom of the
            // screen whenever more than 5 cards were in hand, stealing scroll-wheel zoom from the camera.
            if (!RectTransformUtility.RectangleContainsScreenPoint(containerRt, screen, eventCam))
                return false;

            if (EventSystem.current != null)
            {
                var ped = new PointerEventData(EventSystem.current) { position = screen };
                UiRaycastHits.Clear();
                EventSystem.current.RaycastAll(ped, UiRaycastHits);
                if (UiRaycastHits.Count > 0)
                {
                    Transform top = UiRaycastHits[0].gameObject.transform;
                    return top == containerRt || top.IsChildOf(containerRt) || top == transform || top.IsChildOf(transform);
                }
            }

            return true;
        }

        private void HandleRefresh(UnitSelectedEvent evt) { RefreshBar(); }
        private void HandleRefresh(UnitDeselectedEvent evt) { RefreshBar(); }
        private void HandleRefresh(UnitDeathEvent evt) { RefreshBar(); }
        private void HandleRefresh(BuildingDeathEvent evt) { RefreshBar(); }
        private void HandleRefresh(BuildingSpawnEvent evt) { RefreshBar(); }
        private void HandleRefresh(UpgradeResearchedEvent evt) { RefreshBar(); }

        private void HandleHandChanged()
        {
            // Preserve where the player scrolled. Only clamp after layout — resetting
            // to 0 made the strip snap back whenever RefreshHand / seating fired.
            RefreshBar();
        }

        private void HandleFocusedSectorChanged()
        {
            scrollOffset = 0f;
            RefreshBar();
        }

        private bool HandFingerprintChanged()
        {
            var hand = CardDeckController.Instance?.Hand;
            if (hand == null) return lastHandCount != 0;

            int fingerprint = hand.Count * 397;
            for (int i = 0; i < hand.Count; i++)
            {
                var card = hand[i];
                fingerprint = unchecked(fingerprint * 31 + (card != null ? (int)EntityId.ToULong(card.GetEntityId()) : 0));
            }
            var focus = SectorManager.Instance?.ActiveSector;
            fingerprint = unchecked(fingerprint * 31 + (focus != null ? focus.GetHashCode() : 0));
            fingerprint = unchecked(fingerprint * 31 + MainGameMineralsOnHand());

            if (fingerprint == lastHandFingerprint && hand.Count == lastHandCount)
                return false;

            lastHandFingerprint = fingerprint;
            lastHandCount = hand.Count;
            return true;
        }

        public void ApplyMainGameCompactLayout()
        {
            if (!isBuilt) return;
            ApplyPlayingCardLayout();
            RefreshBar();
        }

        public void RefreshBar()
        {
            if (!isBuilt || actionButtons == null) return;
            if (BuildingSiteSelectionController.IsSelecting) return;

            var hand = CardDeckController.Instance?.Hand;
            if (hand == null) return;

            // MainGame hands are tiny — never leave the strip scrolled off-screen.
            if (GameDevTV.RTS.MainGame.MainGameController.IsActive && hand.Count <= 6)
                scrollOffset = 0f;

            // Visible subset for the focused sector — real hand indices stay on the commands.
            var visible = new List<(BlueprintCardSO card, int handIndex)>(hand.Count);
            for (int i = 0; i < hand.Count; i++)
            {
                var card = hand[i];
                if (card == null) continue;
                if (!CardDeckController.IsCardRelevantInFocusedSector(card)) continue;
                visible.Add((card, i));
            }

            lastHandCount = hand.Count;
            int fingerprint = visible.Count * 397;
            for (int i = 0; i < visible.Count; i++)
                fingerprint = unchecked(fingerprint * 31 + (int)EntityId.ToULong(visible[i].card.GetEntityId()));
            var focus = SectorManager.Instance?.ActiveSector;
            fingerprint = unchecked(fingerprint * 31 + (focus != null ? focus.GetHashCode() : 0));
            fingerprint = unchecked(fingerprint * 31 + MainGameMineralsOnHand());
            lastHandFingerprint = fingerprint;

            EnsureHandSlotCount(Mathf.Max(visible.Count, 1));

            int cardsToShow = Mathf.Min(visible.Count, actionButtons.Length);

            for (int i = 0; i < actionButtons.Length; i++)
            {
                if (actionButtons[i] == null) continue;

                if (i < cardsToShow && visible[i].card != null)
                {
                    var card = visible[i].card;
                    int cardIndex = visible[i].handIndex;
                    string sectorGoal = TerraformingGoalColors.GetSectorGoalForCard(card);

                    if (card is UnlockBuildingCardSO unlockCard && unlockCard.buildingToUnlock != null)
                    {
                        var buildCmd = ScriptableObject.CreateInstance<BuildBuildingCommand>();
                        buildCmd.Building = unlockCard.buildingToUnlock;
                        buildCmd.Name = string.IsNullOrEmpty(unlockCard.cardName)
                            ? unlockCard.buildingToUnlock.Name
                            : unlockCard.cardName;
                        buildCmd.Icon = BlueprintCardIcon.Resolve(unlockCard);
                        buildCmd.Slot = i;
                        buildCmd.HandIndex = cardIndex;
                        buildCmd.GhostPrefab = FindGhostPrefabForBuilding(unlockCard.buildingToUnlock);

                        actionButtons[i].EnableFor(buildCmd, null, () =>
                        {
                            PlayBuildingCard(cardIndex, unlockCard.buildingToUnlock);
                        }, sectorGoal, unlockCard.GetMaterialsPlayCost());
                        ApplyMainGameMineralLock(actionButtons[i], card);
                        actionButtons[i].BindSlot(cardIndex, false);
                    }
                    else
                    {
                        var playCmd = ScriptableObject.CreateInstance<PlayCardCommand>();
                        playCmd.Name = card.cardName;
                        playCmd.Icon = BlueprintCardIcon.Resolve(card);
                        playCmd.Slot = i;
                        playCmd.HandIndex = cardIndex;
                        playCmd.MaterialsCost = card.GetMaterialsPlayCost();

                        int capturedIndex = cardIndex;
                        var capturedCard = card;
                        actionButtons[i].EnableFor(playCmd, null, () =>
                        {
                            // MainGame Survey Team: play immediately even while time is paused.
                            // PlayerInput.ActivateAction used to swallow PlayCard at timeScale=0.
                            if (GameDevTV.RTS.MainGame.MainGameController.IsActive
                                && (capturedCard is ScoutingCardSO || capturedCard is PlanetProjectCardSO || capturedCard is OutbreakProtocolCardSO)
                                && CardDeckController.Instance != null)
                            {
                                CardDeckController.Instance.PlayCard(capturedIndex);
                                return;
                            }
                            Bus<CommandSelectedEvent>.Raise(owner, new CommandSelectedEvent(playCmd));
                        }, sectorGoal, playCmd.MaterialsCost);
                        ApplyMainGameMineralLock(actionButtons[i], card);
                        bool survey = card is ScoutingCardSO scout
                            && scout.scoutingType == ScoutingCardSO.ScoutingType.SurveyDrone;
                        actionButtons[i].BindSlot(cardIndex, survey);
                    }
                }
                else
                {
                    actionButtons[i].Disable();
                }
            }

            FitLayoutToActiveCards();
            RefreshPickedCards();
        }

        /// <summary>
        /// Clone UIActionButton slots so a large scrollable hand is never truncated by
        /// the original 9–12 prefab buttons.
        /// </summary>
        private void EnsureHandSlotCount(int needed)
        {
            if (actionButtons == null || actionButtons.Length == 0) return;
            int target = Mathf.Max(needed, actionButtons.Length);
            // Cap runaway clones; handSize is 24.
            target = Mathf.Min(target, 32);
            if (actionButtons.Length >= target) return;

            var template = actionButtons[0];
            if (template == null) return;

            var list = new List<UIActionButton>(actionButtons);
            while (list.Count < target)
            {
                var clone = Instantiate(template, transform);
                clone.name = list.Count.ToString();
                clone.gameObject.SetActive(true);
                list.Add(clone);
            }
            actionButtons = list.ToArray();
            ApplyPlayingCardLayout();
        }

        static int MainGameMineralsOnHand()
        {
            var colony = GameDevTV.RTS.MainGame.MainGameController.Instance?.Colony;
            if (!GameDevTV.RTS.MainGame.MainGameController.IsActive || colony == null) return 0;
            return colony.GetStock(GameDevTV.RTS.MainGame.MainGameResourceId.Minerals);
        }

        /// <summary>Card hazards (PK Card disasters): short risk line for a hand card, empty before the prologue is complete.</summary>
        static string MainGameRiskBadge(BlueprintCardSO card)
        {
            var colony = GameDevTV.RTS.MainGame.MainGameController.Instance?.Colony;
            if (colony == null || !colony.TerraformChapterActive || card == null) return "";
            int rarity = (int)card.Rarity;
            MainGameCardRisk r;
            if (card is PlanetProjectCardSO pp)
                r = colony.ProjectRisk(pp.project);
            else if (card is UnlockBuildingCardSO ub && ub.buildingToUnlock != null)
            {
                if (BuildingSiteRegistry.IsMineBuilding(ub.buildingToUnlock))
                    r = colony.MineRisk(rarity);
                else if (MainGameCardMap.TryGetMainGameId(ub, out var id) && id != MainGameBuildingId.CommandPost)
                    r = colony.BuildingRisk(id, rarity);
                else return "";
            }
            else return "";
            return MainGameHazardData.ShortRisk(r);
        }

        static void ApplyMainGameMineralLock(UIActionButton button, BlueprintCardSO card)
        {
            if (!GameDevTV.RTS.MainGame.MainGameController.IsActive || button == null) return;
            int cost = GameDevTV.RTS.MainGame.MainGameCardMap.MineralCost(card);
            if (cost <= 0 && card is GameDevTV.RTS.Player.PlanetProjectCardSO ppCard)
                cost = ppCard.GetMaterialsPlayCost();
            int have = MainGameMineralsOnHand();
            var cargoColony = GameDevTV.RTS.MainGame.MainGameController.Instance?.Colony;
            string cargoText = null;
            if (cargoColony != null && card is GameDevTV.RTS.Player.UnlockBuildingCardSO cargoUnlock
                && GameDevTV.RTS.MainGame.MainGameCardMap.TryGetMainGameId(cargoUnlock, out var cargoId)
                && (cargoColony.ShipCargoLeft(cargoId) > 0 || cargoId == GameDevTV.RTS.MainGame.MainGameBuildingId.Kilopower
                    || (MainGameColony.ShipCargoStart(cargoId) > 0 && !cargoColony.FabricationResearched)))
            {
                cost = cargoColony.PlacementCost(cargoId);
                cargoText = cargoColony.PlacementCostText(cargoId);
            }
            button.ApplyMainGameMinerals(cost, have, cargoText);
            button.ApplyMainGameRisk(MainGameRiskBadge(card));

            var colony = GameDevTV.RTS.MainGame.MainGameController.Instance?.Colony;
            if (colony == null || cost > 0 && have < cost) return;
            if (card is not GameDevTV.RTS.Player.UnlockBuildingCardSO unlock) return;
            if (!GameDevTV.RTS.MainGame.MainGameCardMap.TryGetMainGameId(unlock, out var id)
                || id != GameDevTV.RTS.MainGame.MainGameBuildingId.Aquifer)
                return;
            if (colony.MainGameStep < 4 || colony.SecondIceDrill()) return;
            if (colony.CanPlaceAnywhere(GameDevTV.RTS.MainGame.MainGameBuildingId.Aquifer)) return;
            if (!colony.SecondIceObjectiveFound)
            {
                button.SetMainGameHandHint("Survey until the new ice deposit is revealed.");
                return;
            }
            button.SetMainGameHandHint(
                "Place beside the new ice — empty hex within 3 of that deposit, not the first.");
        }

#if UNITY_EDITOR
        /// <summary>CLI bot: start placement ghost without UI click (works when button is non-interactable).</summary>
        public static bool EditorPlaytestSelectHandCard(string nameContains)
        {
            if (string.IsNullOrEmpty(nameContains) || CardDeckController.Instance == null) return false;
            var hand = CardDeckController.Instance.Hand;
            for (int i = 0; i < hand.Count; i++)
            {
                var card = hand[i];
                if (card == null) continue;
                string cardName = card.cardName ?? card.name ?? "";
                bool match = cardName.IndexOf(nameContains, System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!match && card is UnlockBuildingCardSO unlock && unlock.buildingToUnlock != null)
                {
                    string b = unlock.buildingToUnlock.Name ?? "";
                    match = b.IndexOf(nameContains, System.StringComparison.OrdinalIgnoreCase) >= 0
                        || HandCardMatchesStepAlias(nameContains, unlock.buildingToUnlock.Name);
                }
                if (!match && card is ScoutingCardSO)
                    match = nameContains.IndexOf("Survey", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!match) continue;

                if (card is UnlockBuildingCardSO build && build.buildingToUnlock != null)
                {
                    instance?.PlayBuildingCard(i, build.buildingToUnlock);
                    return GameDevTV.RTS.Player.PlayerInput.PlacementGhostActive;
                }

                if (GameDevTV.RTS.MainGame.MainGameController.IsActive)
                {
                    CardDeckController.Instance.PlayCard(i);
                    return true;
                }
            }

            return false;
        }

        static bool HandCardMatchesStepAlias(string stepKey, string buildingName)
        {
            if (string.IsNullOrEmpty(buildingName)) return false;
            if (stepKey.IndexOf("Atmosphere", System.StringComparison.OrdinalIgnoreCase) >= 0
                && (buildingName.IndexOf("Atmosphere Processor", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || buildingName.IndexOf("Oxygen Processor", System.StringComparison.OrdinalIgnoreCase) >= 0))
                return true;
            if ((stepKey.IndexOf("Windmill", System.StringComparison.OrdinalIgnoreCase) >= 0
                 || stepKey.IndexOf("Wind", System.StringComparison.OrdinalIgnoreCase) >= 0)
                && (buildingName.IndexOf("Wind", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || buildingName.IndexOf("Windmill", System.StringComparison.OrdinalIgnoreCase) >= 0))
                return true;
            return false;
        }
#endif

        public void PlayBuildingCard(int cardIndex, BuildingSO building)
        {
            if (building == null) return;

            // MainGame places via ice-range Preview — skip Acts power / materials / geology click gates.
            // Picking a card never starts the shift clock.
            bool prologue = GameDevTV.RTS.MainGame.MainGameController.IsActive;
            if (prologue)
            {
                int cost = GameDevTV.RTS.MainGame.MainGameCardMap.MineralCost(building);
                var playColony = GameDevTV.RTS.MainGame.MainGameController.Instance?.Colony;
                if (playColony != null && GameDevTV.RTS.MainGame.MainGameCardMap.TryGetMainGameId(building, out var playId))
                    cost = playColony.PlacementCost(playId);
                int have = MainGameMineralsOnHand();
                if (cost > 0 && have < cost)
                {
                    ExplorationManager.NotifyPlacementFailed(
                        $"Need {cost} materials to build {building.Name} (have {have}).",
                        ResolveErrorHintPosition());
                    return;
                }
            }
            bool colonyActs = ColonyActManager.Instance != null;
            if (!prologue && !colonyActs && !PowerGridManager.CanPlayBuildingForPower(building, owner))
            {
                float gen = PowerGridManager.GetBoardPowerGeneration(owner);
                float used = PowerGridManager.GetBoardPowerUpkeep(owner);
                float need = PowerGridManager.GetBuildingPowerUpkeep(building);
                float free = gen - used;
                Vector3 hint = ResolveErrorHintPosition();
                ExplorationManager.NotifyPlacementFailed(
                    $"Not enough spare power for {building.Name} " +
                    $"(needs +{need:0.#}; {gen:0.#} gen / {used:0.#} used / {free:0.#} free). " +
                    "Build more Solar or demolish consumers.",
                    hint);
                return;
            }

            if (!prologue)
            {
                int matCost = ReservedSiteBuildUtility.GetMaterialsCost(building);
                int haveMats = Supplies.Materials != null && Supplies.Materials.TryGetValue(owner, out int m) ? m : 0;
                if (matCost > 0 && haveMats < matCost)
                {
                    ExplorationManager.NotifyPlacementFailed(
                        $"Need {matCost} Materials to place {building.Name} (have {haveMats}).",
                        ResolveErrorHintPosition());
                    return;
                }

                // Geology-gated cards: must already have a matching sector available.
                if (DiscoverySystem.TryGetRequiredSectorFeature(building, out var needFeature)
                    && !DiscoverySystem.IsSectorFeatureDiscovered(needFeature))
                {
                    ExplorationManager.NotifyPlacementFailed(
                        $"Discover a {DiscoverySystem.DescribeSectorFeature(needFeature)} sector before placing {building.Name}.",
                        ResolveErrorHintPosition());
                    return;
                }
            }

            if (!prologue && ColonyActManager.Instance != null)
            {
                int weekCost = CardDeckController.GetWeekCost(building);
                if (weekCost > ColonyActManager.Instance.WeeksRemaining)
                {
                    ExplorationManager.NotifyPlacementFailed(
                        $"Need {weekCost} week{(weekCost == 1 ? "" : "s")} to play {building.Name} (have {ColonyActManager.Instance.WeeksRemaining}).",
                        ResolveErrorHintPosition());
                    return;
                }
            }

            if (BuildingSiteRegistry.IsCommandPostBuilding(building)
                && !SectorColonization.TryResolveCommandPostTargetSector(
                    Camera.main != null ? Camera.main.transform.position : Vector3.zero,
                    out _,
                    out string cpFail))
            {
                ExplorationManager.NotifyPlacementFailed(
                    cpFail ?? "Q/E to an unclaimed sector, then place the Command Post there.",
                    ResolveErrorHintPosition());
                return;
            }

            // Mines: player ghost-places onto a discovered deposit (no auto-build).
            if (BuildingSiteRegistry.IsMineBuilding(building))
            {
                if (!DiscoverySystem.HasDiscoveredMineDeposit(building))
                {
                    DiscoverySystem.TryGetMineResourceType(building, out string type);
                    ExplorationManager.NotifyPlacementFailed(
                        $"No discovered {type ?? "resource"} deposit yet. Survey first, then place {building.Name} on that pad.",
                        ResolveErrorHintPosition());
                    return;
                }
            }

            var buildCmd = ScriptableObject.CreateInstance<BuildBuildingCommand>();
            buildCmd.Name = building.Name;
            buildCmd.Building = building;
            buildCmd.Icon = building.Icon;
            buildCmd.HandIndex = cardIndex;
            buildCmd.GhostPrefab = FindGhostPrefabForBuilding(building);
            Bus<CommandSelectedEvent>.Raise(owner, new CommandSelectedEvent(buildCmd));
        }

        private static Vector3 ResolveErrorHintPosition()
        {
            if (Camera.main != null && Mouse.current != null)
            {
                Vector2 screen = Mouse.current.position.ReadValue();
                Ray ray = Camera.main.ScreenPointToRay(screen);
                if (Physics.Raycast(ray, out RaycastHit hit, 5000f, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore))
                    return hit.point;
            }

            var camTarget = GameObject.Find("Camera Target");
            if (camTarget != null) return camTarget.transform.position + Vector3.up * 2f;
            return Vector3.zero;
        }

        private GameObject FindGhostPrefabForBuilding(BuildingSO buildingSO)
        {
            if (buildingSO == null) return null;
            var allCommands = Resources.FindObjectsOfTypeAll<BuildBuildingCommand>();
            foreach (var cmd in allCommands)
            {
                if (cmd != null && cmd.Building != null && cmd.Building.Name == buildingSO.Name && cmd.GhostPrefab != null)
                    return cmd.GhostPrefab;
            }
            return buildingSO.Prefab;
        }

        /// <summary>Power advisor (t736u): start placing a building card from the hand, like clicking it.</summary>
        public static bool AdvisorPlayBuildingCard(string nameContains) => AdvisorPlayBuildingCard(nameContains, MainGameBuildingId.None);

        public static bool AdvisorPlayBuildingCard(string nameContains, MainGameBuildingId id)
        {
            if (MainGamePrologueGlobe.GlobeOpen) MainGamePlanetMapUI.Instance.Close();
            if (instance == null || CardDeckController.Instance == null) return false;
            int i = FindHandBuildingCard(nameContains, id);
            if (i < 0) return false;
            var build = (UnlockBuildingCardSO)CardDeckController.Instance.Hand[i];
            instance.PlayBuildingCard(i, build.buildingToUnlock);
            return GameDevTV.RTS.Player.PlayerInput.PlacementGhostActive;
        }

        /// <summary>HGW-407: hand index of a building card, matched by building id first and then by name.</summary>
        public static int FindHandBuildingCard(string nameContains, MainGameBuildingId id)
        {
            var deck = CardDeckController.Instance;
            if (deck == null) return -1;
            var hand = deck.Hand;
            int byName = -1, other = -1;
            for (int i = 0; i < hand.Count; i++)
            {
                var card = hand[i];
                if (card is not UnlockBuildingCardSO build || build.buildingToUnlock == null) continue;
                if (id != MainGameBuildingId.None && MainGameCardMap.TryGetMainGameId(build.buildingToUnlock, out var mapped))
                {
                    if (mapped == id) return i;
                    if (mapped != MainGameBuildingId.None)
                    {
                        if (other < 0 && !string.IsNullOrEmpty(nameContains)
                            && ((card.cardName ?? card.name ?? "").IndexOf(nameContains, System.StringComparison.OrdinalIgnoreCase) >= 0
                                || (build.buildingToUnlock.Name ?? "").IndexOf(nameContains, System.StringComparison.OrdinalIgnoreCase) >= 0)) other = i;
                        continue;
                    }
                }
                if (byName >= 0 || string.IsNullOrEmpty(nameContains)) continue;
                string cardName = card.cardName ?? card.name ?? "";
                string b = build.buildingToUnlock.Name ?? "";
                if (cardName.IndexOf(nameContains, System.StringComparison.OrdinalIgnoreCase) >= 0
                    || b.IndexOf(nameContains, System.StringComparison.OrdinalIgnoreCase) >= 0) byName = i;
            }
            return byName >= 0 ? byName : other;
        }

        /// <summary>HGW-407: whether AdvisorPlayBuildingCard would start placing this card.</summary>
        public static bool CanPlayHandCard(string nameContains, MainGameBuildingId id, out string why)
        {
            why = "";
            int i = FindHandBuildingCard(nameContains, id);
            if (i < 0) { why = $"The {nameContains} card is not in your hand right now."; return false; }
            var building = ((UnlockBuildingCardSO)CardDeckController.Instance.Hand[i]).buildingToUnlock;
            var col = MainGameController.Instance?.Colony;
            int cost = MainGameCardMap.MineralCost(building);
            if (col != null && MainGameCardMap.TryGetMainGameId(building, out var playId)) cost = col.PlacementCost(playId);
            int have = MainGameMineralsOnHand();
            if (cost > 0 && have < cost) { why = $"Need {cost} Materials to build {building.Name} (have {have})."; return false; }
            if (BuildingSiteRegistry.IsMineBuilding(building) && !DiscoverySystem.HasDiscoveredMineDeposit(building))
            { why = $"No discovered deposit for {building.Name} yet."; return false; }
            return true;
        }
    
        // ── HGW-388 guide spotlight: locate a hand card / scroll arrow (read-only) ──
        public static BottomBarActionsUI GuideInstance => instance;

        /// <summary>Hand slot showing the card whose name contains <paramref name="key"/>; -1 side if scrolled out of view.</summary>
        public bool GuideFindHandCard(string key, out RectTransform slotRt, out int hiddenSide)
        {
            slotRt = null;
            hiddenSide = 0;
            if (string.IsNullOrEmpty(key) || actionButtons == null) return false;
            var deck = CardDeckController.Instance;
            if (deck == null) return false;
            for (int i = 0; i < actionButtons.Length; i++)
            {
                var slot = actionButtons[i];
                if (slot == null || !slot.IsActive || !slot.gameObject.activeInHierarchy) continue;
                int handIndex = slot.HandIndexForPlaythrough;
                if (handIndex < 0 || handIndex >= deck.Hand.Count) continue;
                var card = deck.Hand[handIndex];
                if (card == null || card.cardName == null) continue;
                if (card.cardName.IndexOf(key, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                slotRt = slot.GetComponent<RectTransform>();
                if (containerRt != null)
                {
                    var c = new Vector3[4];
                    slotRt.GetWorldCorners(c);
                    var v = new Vector3[4];
                    containerRt.GetWorldCorners(v);
                    float mid = (c[0].x + c[2].x) * 0.5f;
                    if (mid < v[0].x) hiddenSide = -1;
                    else if (mid > v[2].x) hiddenSide = 1;
                }
                return true;
            }
            return false;
        }

        /// <summary>Guide callout click: scroll the hand so the card whose name contains the key is in view.</summary>
        public bool GuideScrollToHandCard(string key)
        {
            if (!GuideFindHandCard(key, out var slotRt, out int side) || slotRt == null || cardsRt == null) return false;
            if (side == 0) return true;
            var c = new Vector3[4];
            slotRt.GetWorldCorners(c);
            float scale = containerRt != null ? Mathf.Max(0.0001f, containerRt.lossyScale.x) : 1f;
            float mid = cardsRt.InverseTransformPoint((c[0] + c[2]) * 0.5f).x;
            scrollOffset = viewportWidth * 0.5f - mid;
            ClampScroll();
            ApplyScrollOffset();
            return true;
        }

        /// <summary>Visible hand scroll arrow on the given side (-1 left "<<", +1 right ">>").</summary>
        public RectTransform GuideScrollArrow(int side)
        {
            var b = side < 0 ? moreLeftButton : moreRightButton;
            return b != null && b.gameObject.activeInHierarchy ? (RectTransform)b.transform : null;
        }

        public bool GuideHandVisible => containerRt != null && containerRt.gameObject.activeInHierarchy && !ShipHudDeclutter.Active;

        /// <summary>HGW-407 pass 2: the hand's visible rects (cards and scroll arrows), for keeping callouts off them.</summary>
        public void GuideCollectHandRects(System.Collections.Generic.List<RectTransform> into)
        {
            into.Clear();
            if (!GuideHandVisible || actionButtons == null) return;
            var v = new Vector3[4];
            var c = new Vector3[4];
            containerRt.GetWorldCorners(v);
            foreach (var slot in actionButtons)
            {
                if (slot == null || !slot.IsActive || !slot.gameObject.activeInHierarchy || !(slot.transform is RectTransform rt)) continue;
                rt.GetWorldCorners(c);
                float mid = (c[0].x + c[2].x) * 0.5f;
                if (mid < v[0].x || mid > v[2].x) continue; // scrolled out of view
                into.Add(rt);
            }
            var l = GuideScrollArrow(-1); if (l != null) into.Add(l);
            var r = GuideScrollArrow(1); if (r != null) into.Add(r);
        }
}
}
