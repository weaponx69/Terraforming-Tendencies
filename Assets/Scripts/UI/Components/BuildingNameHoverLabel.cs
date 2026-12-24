using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.UI;
using GameDevTV.RTS.Units;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace GameDevTV.RTS.UI.Components
{
    /// <summary>
    /// Hides prefab "Building Label" / "Label Canvas" nameplates by default and
    /// shows them only while the pointer is over this building. Forces 14pt.
    /// </summary>
    [RequireComponent(typeof(BaseBuilding))]
    public class BuildingNameHoverLabel : MonoBehaviour
    {
        private const float LabelFontSize = 14f;
        // MainGame keeps nameplates always on (no per-frame hover raycasts) but capped:
        // prefab scale 0.05 × 20pt drew 300-unit-wide names across the cards and side panel.
        private const float MainGameLabelScale = 0.0055f;
        // Distance-scaled so names keep a compact, readable on-screen size: 0.0055 at ~30 m,
        // staying proportionate up close (MinScale 0.0025) and never oversized far away.
        private const float ScalePerMeter = 0.0055f / 30f;
        private const float MainGameMinScale = 0.0025f;
        private const float MainGameMaxScale = 0.012f;
        private static readonly System.Collections.Generic.List<Transform> mainGamePlates =
            new System.Collections.Generic.List<Transform>(32);

        private static bool indoorHidden;
        /// <summary>Called by the MainGame HUD every few frames (these components stay disabled for FPS).</summary>
        public static void TickMainGameNameplates()
        {
            if (mainGamePlates.Count == 0) return;
            bool hideIndoor = MainGameSpectate.IsInsideEnclosedInterior;
            if (hideIndoor != indoorHidden)
            {
                indoorHidden = hideIndoor;
                for (int i = mainGamePlates.Count - 1; i >= 0; i--)
                {
                    var t = mainGamePlates[i];
                    if (t == null) { mainGamePlates.RemoveAt(i); continue; }
                    t.gameObject.SetActive(!hideIndoor);
                }
            }
            if (hideIndoor) return;
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 camPos = cam.transform.position;
            for (int i = mainGamePlates.Count - 1; i >= 0; i--)
            {
                var t = mainGamePlates[i];
                if (t == null) { mainGamePlates.RemoveAt(i); continue; }
                if (!t.gameObject.activeInHierarchy) continue;
                float dist = Vector3.Distance(camPos, t.position);
                float s = Mathf.Clamp(dist * ScalePerMeter, MainGameMinScale, MainGameMaxScale);
                // Normalize against actual parent lossyScale so world size stays uniform across all prefabs.
                float parentScale = (t.parent != null && t.parent.lossyScale.x > 0.0005f) ? t.parent.lossyScale.x : 1f;
                t.localScale = Vector3.one * (s / parentScale);
            }
        }
        private const float MainGameLabelFontSize = 10f;
        private bool mainGameStatic;
        private const float MaxHoverDistance = 120f;

        private BaseBuilding building;
        private GameObject labelRoot;
        private TextMeshProUGUI labelTmp;
        private bool visible;

        private void Awake()
        {
            building = GetComponent<BaseBuilding>();
        }

        private void Start()
        {
            if (building == null || IsGhostOrInvalid())
            {
                enabled = false;
                return;
            }

            // MainGame: N buildings × raycasts/frame was crushing Editor FPS.
            // Cap the nameplate once, leave it on, and stop updating.
            if (MainGameController.IsActive)
            {
                mainGameStatic = true;
                CacheLabel();
                ApplyMainGameCap();
                enabled = false;
                return;
            }

            CacheLabel();
            SetVisible(false);
        }

        private void LateUpdate()
        {
            if (building == null || IsGhostOrInvalid())
            {
                SetVisible(false);
                return;
            }

            if (labelRoot == null)
                CacheLabel();
            if (labelRoot == null) return;

            bool want = IsPointerOverThisBuilding();
            if (want != visible)
                SetVisible(want);
        }

        private void OnDisable()
        {
            if (mainGameStatic) return;
            SetVisible(false);
        }

        private void ApplyMainGameCap()
        {
            if (labelRoot == null) return;
            float parentScale = (labelRoot.transform.parent != null && labelRoot.transform.parent.lossyScale.x > 0.0005f)
                ? labelRoot.transform.parent.lossyScale.x
                : 1f;
            labelRoot.transform.localScale = Vector3.one * (MainGameLabelScale / parentScale);
            if (labelTmp != null)
            {
                labelTmp.enableAutoSizing = false;
                labelTmp.fontSize = MainGameLabelFontSize;
                labelTmp.fontSizeMin = MainGameLabelFontSize;
                labelTmp.fontSizeMax = MainGameLabelFontSize;
                labelTmp.textWrappingMode = TextWrappingModes.NoWrap;
                labelTmp.raycastTarget = false;
                labelTmp.outlineWidth = 0.2f;
                labelTmp.outlineColor = new Color32(0, 0, 0, 255);
            }
            visible = true;
            if (!labelRoot.activeSelf) labelRoot.SetActive(true);
            if (!mainGamePlates.Contains(labelRoot.transform))
                mainGamePlates.Add(labelRoot.transform);
        }

        private bool IsGhostOrInvalid()
        {
            if (building == null) return true;
            string n = building.gameObject.name;
            return n.StartsWith("Ghost_", System.StringComparison.Ordinal)
                || n.StartsWith("GhostPreview_", System.StringComparison.Ordinal);
        }

        private void CacheLabel()
        {
            Transform canvas = FindChildRecursive(transform, "Label Canvas");
            if (canvas != null)
            {
                labelRoot = canvas.gameObject;
                labelTmp = canvas.GetComponentInChildren<TextMeshProUGUI>(true);
            }
            else
            {
                Transform label = FindChildRecursive(transform, "Building Label");
                if (label == null) return;
                labelRoot = label.gameObject;
                labelTmp = label.GetComponent<TextMeshProUGUI>();
            }

            ApplyFont();
            labelRoot.transform.localScale = Vector3.one * 0.012f;
            if (labelRoot.GetComponentInParent<FaceCamera>() == null
                && labelRoot.GetComponent<FaceCamera>() == null
                && labelRoot.name == "Label Canvas")
            {
                labelRoot.AddComponent<FaceCamera>();
            }
        }

        private void ApplyFont()
        {
            if (labelTmp == null) return;
            labelTmp.enableAutoSizing = false;
            labelTmp.fontSize = LabelFontSize;
            labelTmp.fontSizeMin = LabelFontSize;
            labelTmp.fontSizeMax = LabelFontSize;
            labelTmp.raycastTarget = false;
        }

        private void SetVisible(bool on)
        {
            visible = on;
            if (labelRoot != null && labelRoot.activeSelf != on)
                labelRoot.SetActive(on);
            if (on) ApplyFont();
        }

        private bool IsPointerOverThisBuilding()
        {
            if (Camera.main == null) return false;
            if (UiPlaythroughUtil.PointerBlocksWorldInteraction())
                return false;

            var mouse = Mouse.current;
            if (mouse == null) return false;
            Ray ray = Camera.main.ScreenPointToRay(mouse.position.ReadValue());
            if (!Physics.Raycast(ray, out RaycastHit hit, MaxHoverDistance))
                return false;

            var hitBuilding = hit.collider.GetComponentInParent<BaseBuilding>();
            return hitBuilding == building;
        }

        private static Transform FindChildRecursive(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindChildRecursive(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
