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
            MainGameConstruction.CollectSiteNameplates(sitePlates);
            if (mainGamePlates.Count == 0 && sitePlates.Count == 0) return;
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
            DeclutterMainGameNameplates(cam);
        }

        // HGW-407 pass 2: stack nameplates that collide and keep them off the guide callout.
        sealed class Plate
        {
            public Vector3 Home;
            public TextMeshProUGUI Text;
            public float Width, Height;
            public string Measured;
        }
        static readonly System.Collections.Generic.Dictionary<Transform, Plate> plates = new();
        static readonly System.Collections.Generic.List<Transform> order = new();
        static readonly System.Collections.Generic.List<Rect> placedRects = new();

        static readonly System.Collections.Generic.List<Transform> sitePlates = new();

        static void DeclutterMainGameNameplates(Camera cam)
        {
            if (plates.Count > mainGamePlates.Count + sitePlates.Count + 16)
            {
                var dead = new System.Collections.Generic.List<Transform>();
                foreach (var k in plates.Keys) if (k == null) dead.Add(k);
                foreach (var k in dead) plates.Remove(k);
            }
            order.Clear();
            int total = mainGamePlates.Count + sitePlates.Count;
            for (int i = 0; i < total; i++)
            {
                var t = i < mainGamePlates.Count ? mainGamePlates[i] : sitePlates[i - mainGamePlates.Count];
                if (i >= mainGamePlates.Count && order.Contains(t)) continue;
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                if (!plates.TryGetValue(t, out var p))
                {
                    p = new Plate { Home = t.localPosition, Text = t.GetComponentInChildren<TextMeshProUGUI>(true) };
                    plates[t] = p;
                }
                t.localPosition = p.Home;
                if (p.Text != null) order.Add(t);
            }
            // Lowest on screen first, so the others stack upward above it.
            order.Sort((a, b) => cam.WorldToScreenPoint(a.position).y.CompareTo(cam.WorldToScreenPoint(b.position).y));
            placedRects.Clear();
            bool hasCallout = MainGameGuideSpotlight.TryGetCalloutScreenRect(out Rect calloutRect);
            bool hasFrame = MainGameGuideSpotlight.TryGetFrameScreenRect(out Rect frameRect);
            if (hasFrame && hasCallout && frameRect.yMax >= calloutRect.yMin - 60f && frameRect.yMin <= calloutRect.yMax + 60f
                && frameRect.xMax >= calloutRect.xMin && frameRect.xMin <= calloutRect.xMax)
            {
                frameRect = Rect.MinMaxRect(Mathf.Min(frameRect.xMin, calloutRect.xMin), Mathf.Min(frameRect.yMin, calloutRect.yMin),
                    Mathf.Max(frameRect.xMax, calloutRect.xMax), Mathf.Max(frameRect.yMax, calloutRect.yMax));
                hasCallout = false;
            }
            float sw = Screen.width, sh = Screen.height;
            const float edge = 8f;
            foreach (var t in order)
            {
                var p = plates[t];
                var tmp = p.Text;
                Bounds tb = tmp.textBounds;
                Vector3 mid = tb.size.x > 0f ? tmp.transform.TransformPoint(tb.center) : tmp.transform.position;
                Vector3 sp = cam.WorldToScreenPoint(mid);
                if (sp.z <= 0f) continue;
                if (p.Measured != tmp.text)
                {
                    Vector2 pref = tmp.GetPreferredValues(tmp.text);
                    p.Width = pref.x; p.Height = Mathf.Max(pref.y, tmp.fontSize);
                    p.Measured = tmp.text;
                }
                float unit = tmp.transform.lossyScale.y;
                Vector3 top = cam.WorldToScreenPoint(mid + cam.transform.up * unit);
                float px = Mathf.Abs(top.y - sp.y);
                if (px <= 0.0001f) continue;
                float tw = tb.size.x > 0f ? tb.size.x : p.Width;
                float th = tb.size.y > 0f ? Mathf.Max(tb.size.y, p.Height * 0.8f) : p.Height;
                float w = tw * px + 12f, h = th * px + 6f;
                var r = new Rect(sp.x - w * 0.5f, sp.y - h * 0.5f, w, h);
                // HGW-407 pass 3: keep a visible label fully on screen and off the guide frame.
                bool onScreen = sp.x >= -w * 0.5f && sp.x <= sw + w * 0.5f && sp.y >= 0f && sp.y <= sh;
                if (onScreen)
                {
                    r.x = Mathf.Clamp(r.x, edge, Mathf.Max(edge, sw - w - edge));
                    r.y = Mathf.Clamp(r.y, edge, Mathf.Max(edge, sh - h - edge));
                }
                for (int pass = 0; pass < 8; pass++)
                {
                    bool moved = false;
                    foreach (var o in placedRects)
                    {
                        if (!r.Overlaps(o)) continue;
                        r.y = o.yMax + 1f; moved = true;
                    }
                    if (hasCallout && r.Overlaps(calloutRect)) { r.y = calloutRect.yMax + 1f; moved = true; }
                    if (hasFrame && r.Overlaps(frameRect))
                    {
                        // Step beside the frame when there is room, otherwise below it.
                        float leftX = frameRect.xMin - w - 1f, rightX = frameRect.xMax + 1f;
                        bool leftOk = leftX >= edge, rightOk = rightX + w <= sw - edge;
                        if (leftOk && (!rightOk || r.center.x <= frameRect.center.x)) r.x = leftX;
                        else if (rightOk) r.x = rightX;
                        else r.y = frameRect.yMin - h - 1f;
                        moved = true;
                    }
                    if (!moved) break;
                }
                if (onScreen && r.yMax > sh - edge) r.y = Mathf.Max(edge, sh - h - edge);
                placedRects.Add(r);
                float dx = r.center.x - sp.x, dy = r.center.y - sp.y;
                if (Mathf.Abs(dx) > 0.01f || Mathf.Abs(dy) > 0.01f)
                    t.position += (cam.transform.right * dx + cam.transform.up * dy) * (unit / px);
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
