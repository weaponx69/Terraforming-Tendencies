using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Units;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using PlayerInput = GameDevTV.RTS.Player.PlayerInput;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// HGW-168 (Brian t779u): click-to-enter 3D cutaway for crewed buildings, the Starship's UX on a dome. Left-click a finished
    /// Habitat (or "Enter Habitat" in its right-click menu) and the camera settles on the cutaway, the outdoor HUD steps aside
    /// (same declutter as the Starship), and a compact navy bar above the timeline shows the building and EXIT (Esc). Only one
    /// interior is open at a time: opening one closes the Starship view or another building; Esc / EXIT puts the outdoor camera
    /// and the building shell back. Layouts live in <see cref="BuildingInteriorLayouts"/>. Visual only.
    /// </summary>
    public sealed class BuildingInteriorView : MonoBehaviour
    {
        public static BuildingInteriorView Instance { get; private set; }
        public static bool IsOpen => BuildingInterior3D.Open != null && Instance != null && Instance.target != null;
        public static BaseBuilding OpenBuilding => IsOpen ? Instance.target : null;
        public const string RefuseCardNote = "Close the building view (Esc) to place buildings outside.";

        static readonly Color Navy = new Color32(0x0B, 0x1E, 0x3F, 235);
        static readonly Color CardNavy = new Color32(0x12, 0x2A, 0x57, 255);
        static readonly Color Cyan = new Color32(0x00, 0xC2, 0xFF, 255);
        static readonly Color White = new Color32(0xF5, 0xF5, 0xF5, 255);
        static readonly Color ExitRed = new Color32(0xE6, 0x39, 0x46, 255);

        BaseBuilding target;
        BuildingInterior3D interior;
        GameObject canvasGo;
        TMP_FontAsset font;
        TextMeshProUGUI titleText, hintText;
        static PlayerInput.MainGameCameraPose savedCamera;

        /// <summary>The layout for this building when it can be entered now (finished, has an interior), else null.</summary>
        public static IBuildingInteriorLayout LayoutFor(BaseBuilding b)
        {
            if (b == null || !MainGameController.IsActive) return null;
            if (b.Progress.State != BuildingProgress.BuildingState.Completed) return null;
            string name = b.ResolvedBuildingSO != null ? b.ResolvedBuildingSO.Name : b.name;
            return BuildingInteriorLayouts.For(name);
        }

        public static bool CanEnter(BaseBuilding b) => LayoutFor(b) != null;

        /// <summary>Open this building's cutaway. False when it has no interior (caller does what it did before).</summary>
        public static bool TryOpen(BaseBuilding b)
        {
            var layout = LayoutFor(b);
            if (layout == null) return false;
            if (IsOpen && Instance.target == b) return true;
            bool firstOpen = !IsOpen;
            if (IsOpen) Instance.CloseInterior();
            // One interior at a time: leave the Starship first (it hands back the colony camera), then capture that camera.
            if (MainGameShipView3D.IsOpen || MainGameStarshipInteriorUI.IsOpen) { MainGameStarshipInteriorUI.Close(); firstOpen = true; }
            if (MainGameSpectate.IsActive) MainGameSpectate.Exit(restoreCamera: true);
            PlayerInput.CancelActivePlacement();
            int tile = FindTile(b, layout);
            var room = BuildingInterior3D.Ensure(b.transform, layout, tile);
            if (room == null) return false;
            if (Instance == null) Instance = new GameObject(nameof(BuildingInteriorView)).AddComponent<BuildingInteriorView>();
            Instance.target = b;
            Instance.interior = room;
            var pi = PlayerInput.Instance;
            if (firstOpen && pi != null) savedCamera = pi.CaptureMainGameCameraPose();
            room.SetOpen(true, Cam());
            ShipHudDeclutter.Hide();
            Instance.Show(layout);
            Instance.FrameCamera();
            return true;
        }

        /// <summary>EXIT / Esc: close the cutaway, put the shell, the HUD and the colony camera back.</summary>
        public static void Close() => Close(restoreCamera: true);

        public static void Close(bool restoreCamera)
        {
            if (Instance == null || Instance.target == null) { if (BuildingInterior3D.Open != null) BuildingInterior3D.Open.SetOpen(false, null); return; }
            Instance.CloseInterior();
            ShipHudDeclutter.Restore();
            if (restoreCamera && savedCamera.Valid && PlayerInput.Instance != null)
                PlayerInput.Instance.RestoreMainGameCameraPose(savedCamera);
            savedCamera = default;
        }

        public static bool ConsumeEscape()
        {
            if (!IsOpen || PauseMenuUI.IsOpen) return false;
            Close();
            return true;
        }

        void CloseInterior()
        {
            if (interior != null) interior.SetOpen(false, null);
            interior = null;
            target = null;
            if (canvasGo != null) canvasGo.SetActive(false);
        }

        static Camera Cam()
        {
            var pi = PlayerInput.Instance;
            return pi != null && pi.GameplayCamera != null ? pi.GameplayCamera : Camera.main;
        }

        /// <summary>The colony board tile under this building (the dots' home tile for the crew who live there).</summary>
        static int FindTile(BaseBuilding b, IBuildingInteriorLayout layout)
        {
            var ctrl = MainGameController.Instance;
            var colony = ctrl != null ? ctrl.Colony : null;
            if (colony == null) return -1;
            int best = -1;
            float bestSq = float.MaxValue;
            Vector3 p = b.transform.position;
            var tiles = colony.Board.Tiles;
            for (int i = 0; i < tiles.Count; i++)
            {
                var t = tiles[i];
                if (t == null || t.Building == MainGameBuildingId.None) continue;
                var id = BuildingInteriorLayouts.For(t.Building);
                if (id != layout) continue;
                if (!ctrl.TryGetCell(i, out Vector2Int cell)) continue;
                Vector3 w = GameDevTV.RTS.Player.ColonyTileGrid.CellToWorldOnGround(cell);
                float sq = (new Vector2(w.x - p.x, w.z - p.z)).sqrMagnitude;
                if (sq < bestSq) { bestSq = sq; best = i; }
            }
            return best;
        }

        void FrameCamera()
        {
            var pi = PlayerInput.Instance;
            if (pi == null || interior == null) return;
            var layout = interior.Layout;
            Vector3 focus = interior.ToWorld(new Vector3(0f, layout.FloorY + 0.5f, 0.3f));
            pi.FrameMainGameInterior(focus, layout.ViewRadius * StarshipCommandPostMesh.WorldPerMeter * 4.6f);
        }

        void Update()
        {
            if (target == null) return;
            if (!MainGameController.IsActive || MainMenuUI.IsOpen || interior == null
                || target.Progress.State != BuildingProgress.BuildingState.Completed)
            {
                Close(restoreCamera: MainGameController.IsActive);
                return;
            }
            interior.Tick(Cam());
            ShipHudDeclutter.Enforce();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ── UI: one compact navy bar above the timeline (the Starship bar's style) ──

        void Show(IBuildingInteriorLayout layout)
        {
            if (canvasGo == null) BuildUi();
            canvasGo.SetActive(true);
            titleText.text = "INSIDE THE " + layout.DisplayName.ToUpperInvariant();
            hintText.text = layout.Hint;
        }

        void BuildUi()
        {
            font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
            canvasGo = new GameObject("BuildingInteriorCanvas");
            if (Application.isPlaying) DontDestroyOnLoad(canvasGo);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var bar = Panel("InteriorBar", canvasGo.transform, Navy, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-520, 96), new Vector2(520, 196));
            var top = Panel("Hint", bar, new Color(0, 0, 0, 0), new Vector2(0, 0.52f), new Vector2(1, 1), new Vector2(10, 0), new Vector2(-10, -4));
            top.GetComponent<Image>().raycastTarget = false;
            hintText = Text("HintText", top, "", 19, White, Vector2.zero, Vector2.one, TextAlignmentOptions.Center);
            var row = Panel("Row", bar, new Color(0, 0, 0, 0), new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(8, 6), new Vector2(-8, 0));
            row.GetComponent<Image>().raycastTarget = false;
            titleText = Text("BarTitle", row, "", 18, Cyan, new Vector2(0, 0), new Vector2(0.79f, 1), TextAlignmentOptions.Center);
            titleText.fontStyle = FontStyles.Bold;
            var exit = Panel("Btn_EXIT (Esc)", row, ExitRed, new Vector2(0.8f, 0.08f), new Vector2(1f, 0.95f), Vector2.zero, Vector2.zero);
            var b = exit.gameObject.AddComponent<Button>();
            b.targetGraphic = exit.GetComponent<Image>();
            b.onClick.AddListener(Close);
            Text("Label", exit, "EXIT (Esc)", 17, White, Vector2.zero, Vector2.one, TextAlignmentOptions.Center).fontStyle = FontStyles.Bold;
            if (FindFirstObjectByType<EventSystem>() == null && Application.isPlaying)
                new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
        }

        static RectTransform Panel(string name, Transform parent, Color c, Vector2 aMin, Vector2 aMax, Vector2 offMin, Vector2 offMax)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.offsetMin = offMin; rt.offsetMax = offMax;
            go.GetComponent<Image>().color = c;
            return rt;
        }

        TextMeshProUGUI Text(string name, Transform parent, string s, float size, Color c, Vector2 aMin, Vector2 aMax, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var t = go.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = s; t.fontSize = size; t.color = c; t.alignment = align;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.raycastTarget = false;
            return t;
        }
    }
}

