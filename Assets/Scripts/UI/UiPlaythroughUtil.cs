using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.UI.Components;
using GameDevTV.RTS.UI.Containers;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    public static class UiPlaythroughUtil
    {
        static readonly List<RaycastResult> PointerHits = new(24);

        /// <summary>
        /// EventSystem that speaks Input System. Hand/pause bootstraps used to spawn
        /// <see cref="StandaloneInputModule"/>, which never sees Mouse.current — Continue on the
        /// FIND ICE card and the main-menu buttons then look dead while briefing also freezes the camera.
        /// </summary>
        public static void EnsureEventSystem()
        {
            var es = Object.FindAnyObjectByType<EventSystem>();
            if (es == null)
            {
                var go = new GameObject("EventSystem");
                es = go.AddComponent<EventSystem>();
            }
            var standalone = es.GetComponent<StandaloneInputModule>();
            if (standalone != null)
                Object.Destroy(standalone);
            if (es.GetComponent<InputSystemUIInputModule>() == null)
                es.gameObject.AddComponent<InputSystemUIInputModule>();
        }

        public const string MainGameHudCanvasName = "MainGameHUD_Canvas";

        /// <summary>
        /// True when a UI raycast hit belongs to the main-game HUD canvas and the hit graphic is a raycast target.
        /// Used so HUD overlays (the bottom timeline strip in particular) never pass clicks to the 3D world.
        /// </summary>
        public static bool PointerHitsHudOverlay(IList<RaycastResult> hits)
        {
            if (hits == null) return false;
            for (int i = 0; i < hits.Count; i++)
            {
                var go = hits[i].gameObject;
                if (go == null) continue;
                var canvas = go.GetComponentInParent<Canvas>();
                if (canvas == null) continue;
                canvas = canvas.rootCanvas;
                if (canvas == null || canvas.name != MainGameHudCanvasName) continue;
                var graphic = go.GetComponent<Graphic>();
                if (graphic != null && !graphic.raycastTarget) continue;
                return true;
            }
            return false;
        }

        /// <summary>
        /// True when the pointer is over UI that should consume clicks (not decorative HUD chrome).
        /// </summary>
        public static bool PointerBlocksWorldInteraction()
        {
            if (EventSystem.current == null) return false;

            if (MainGameController.IsActive && MainGameHUD.Instance != null
                && MainGameHUD.Instance.BriefingPointerBlocksWorldAtPointer())
                return true;

            bool overUi = EventSystem.current.IsPointerOverGameObject();

            Vector2 pos = Mouse.current != null
                ? Mouse.current.position.ReadValue()
                : (Vector2)Input.mousePosition;

            PointerHits.Clear();
            var ped = new PointerEventData(EventSystem.current) { position = pos };
            EventSystem.current.RaycastAll(ped, PointerHits);

            // Main-game HUD panels that take raycasts (timeline strip, stats list, chrome chip, complaint bubble,
            // menus...) own the click. Decorative HUD chrome has raycastTarget off, so it never shows up here.
            // Checked from a direct UI raycast at the mouse position, so it does not depend on the EventSystem's
            // cached IsPointerOverGameObject state.
            if (MainGameController.IsActive && PointerHitsHudOverlay(PointerHits))
                return true;

            if (!overUi) return false;

            if (BottomBarActionsUI.IsPointerOverHandStrip)
                return true;

            for (int i = 0; i < PointerHits.Count; i++)
            {
                var go = PointerHits[i].gameObject;
                if (go == null) continue;
                if (go.GetComponentInParent<Button>() != null) return true;
                if (go.GetComponentInParent<UIActionButton>() != null) return true;
                if (go.GetComponentInParent<UnityEngine.UI.InputField>() != null) return true;
                if (go.GetComponentInParent<Scrollbar>() != null) return true;
                if (go.name.IndexOf("Card", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (go.name.IndexOf("Minimap", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (go.name.IndexOf("Menu", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }

            return false;
        }
        public static bool TryScreenCenter(RectTransform rt, out Vector2 screenBottomLeft)
        {
            screenBottomLeft = default;
            if (rt == null) return false;
            Vector3[] corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            screenBottomLeft = (corners[0] + corners[2]) * 0.5f;
            return true;
        }

        public static bool TryScreenCenter(Button button, out Vector2 screenBottomLeft)
        {
            screenBottomLeft = default;
            if (button == null) return false;
            return TryScreenCenter(button.GetComponent<RectTransform>(), out screenBottomLeft);
        }

        /// <summary>
        /// Same UI hit-test path as a player click (Play Mode / connected Editor bot).
        /// Screen position uses Unity's bottom-left origin in the Game view.
        /// </summary>
        public static bool TryPointerClick(Vector2 screenBottomLeft)
        {
            if (EventSystem.current == null) return false;
            var ped = new PointerEventData(EventSystem.current)
            {
                position = new Vector2(screenBottomLeft.x, screenBottomLeft.y),
                button = PointerEventData.InputButton.Left
            };
            var results = new List<RaycastResult>(16);
            EventSystem.current.RaycastAll(ped, results);
            for (int i = 0; i < results.Count; i++)
            {
                var go = results[i].gameObject;
                if (go == null) continue;
                if (ExecuteEvents.Execute(go, ped, ExecuteEvents.pointerClickHandler))
                    return true;
                var button = go.GetComponentInParent<Button>();
                if (button != null && ExecuteEvents.Execute(button.gameObject, ped, ExecuteEvents.pointerClickHandler))
                    return true;
            }
            return false;
        }
    }
}