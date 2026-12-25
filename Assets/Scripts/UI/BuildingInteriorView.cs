using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Units;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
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
        bool enclosedMode;        // Always true: NO cutaways (all building interiors open fully enclosed)
        static bool decluttered;  // the outdoor HUD was stepped aside by this view

        // Direct inside-the-room camera state when opened via click / "Enter" (not via MainGameSpectate).
        Vector3 roomEyeLocal;
        float roomYawDeg;
        float roomPitchDeg;
        bool savedCamOptics;
        float savedNearClip;
        float savedFov;
        bool lookDragging;

        /// <summary>True while BuildingInteriorView itself owns the camera inside an enclosed building room.</summary>
        public static bool DirectInteriorCameraActive => IsOpen && !OpenedBySpectate;

        /// <summary>The layout for this building when it can be entered now (finished, has an interior), else null.</summary>
        public static IBuildingInteriorLayout LayoutFor(BaseBuilding b)
        {
            if (b == null || !MainGameController.IsActive) return null;
            if (b.Progress.State != BuildingProgress.BuildingState.Completed) return null;
            string name = b.ResolvedBuildingSO != null ? b.ResolvedBuildingSO.Name : b.name;
            bool isCommandPost = StarshipCommandPostMesh.FindCommandPost() == b.transform
                || (!string.IsNullOrEmpty(name) && name.IndexOf("Command Post", System.StringComparison.OrdinalIgnoreCase) >= 0);
            if (isCommandPost)
            {
                // Outpost Inflatable Command Center gets its own enclosed 3D interior once built.
                // Home Camp uses the Starship interior; unbuilt Outpost Landing Pad is open-air.
                return MainGameOutpostHub.IsOutpost && MainGameOutpostHub.CommandCenterBuilt
                    ? BuildingInteriorLayouts.CommandCenter
                    : null;
            }
            if (MainGamePowerCableVisuals.IsPowerCableBuilding(b) || BuildingInteriorLayouts.IsOutdoorOnly(name))
                return null;
            var known = BuildingInteriorLayouts.For(name);
            if (known != null) return known;
            return EmptyBuildingInteriorLayout.For(b);
        }

        public static bool CanEnter(BaseBuilding b) => LayoutFor(b) != null;

        /// <summary>Open this building's cutaway. False when it has no interior (caller does what it did before).</summary>
        public static bool TryOpen(BaseBuilding b) => TryOpen(b, false);

        /// <summary>HGW-182: the cutaway Tab-to-colonist opened, so ride-along closes it again when it moves on.</summary>
        public static bool OpenedBySpectate { get; private set; }
        /// <summary>The colony board tile of the open building, or -1.</summary>
        public static int OpenTile => IsOpen && Instance.interior != null ? Instance.interior.Tile : -1;

        /// <summary>Open this building's cutaway. <paramref name="bySpectate"/> keeps ride-along running instead of leaving it.</summary>
        public static bool TryOpen(BaseBuilding b, bool bySpectate) => TryOpen(b, bySpectate, false);

        /// <summary>HGW-183: the open room was opened whole (first-person ride-along), not as a cutaway.</summary>
        public static bool OpenEnclosed => IsOpen && Instance.enclosedMode;

        /// <summary>
        /// HGW-183 (Brian t807u/t810u): <paramref name="enclosed"/> (ride-along only) opens the room whole for first person: roof and near
        /// wall on, no cutaway bar, no camera framing, outdoor HUD left alone. Switching an open room between the two keeps it open.
        /// </summary>
        public static bool TryOpen(BaseBuilding b, bool bySpectate, bool enclosed)
        {
            if (GameOverUI.AnyVisible || MainMenuUI.IsOpen) return false;
            var layout = LayoutFor(b);
            if (layout == null) return false;
            // NO cutaways: every building interior opens fully enclosed (solid walls, floor, ceiling, camera inside).
            bool closed = true;
            if (IsOpen && Instance.target == b)
            {
                // 2026-12-20: ride-along taking over a room the player opened by left-click owns it, so Tab counts it as open.
                if (bySpectate) OpenedBySpectate = true;
                else OpenedBySpectate = false;
                Instance.ApplyMode(closed, layout, bySpectate);
                return true;
            }
            bool firstOpen = !IsOpen;
            if (IsOpen) Instance.CloseInterior();
            // One interior at a time: leave the Starship first (it hands back the colony camera), then capture that camera.
            if (MainGameShipView3D.IsOpen || MainGameStarshipInteriorUI.IsOpen) { MainGameStarshipInteriorUI.Close(); firstOpen = true; }
            if (!bySpectate && MainGameSpectate.IsActive) MainGameSpectate.Exit(restoreCamera: true);
            PlayerInput.CancelActivePlacement();
            int tile = FindTile(b, layout);
            var room = BuildingInterior3D.Ensure(b.transform, layout, tile);
            if (room == null) return false;
            if (Instance == null) Instance = new GameObject(nameof(BuildingInteriorView)).AddComponent<BuildingInteriorView>();
            OpenedBySpectate = bySpectate;
            Instance.target = b;
            Instance.interior = room;
            var pi = PlayerInput.Instance;
            if (firstOpen && pi != null) savedCamera = pi.CaptureMainGameCameraPose();
            room.SetOpen(true, Cam());
            Instance.ApplyMode(closed, layout, bySpectate);
            return true;
        }

        /// <summary>Always opens fully enclosed (NO cutaways). Spectate owns the camera when bySpectate; otherwise we place the camera inside the room.</summary>
        void ApplyMode(bool closed, IBuildingInteriorLayout layout, bool bySpectate)
        {
            enclosedMode = true;
            if (interior != null) interior.SetEnclosed(true);
            if (bySpectate)
            {
                RestoreDirectCamOptics();
                if (decluttered) { ShipHudDeclutter.Restore(); decluttered = false; }
                if (canvasGo != null) canvasGo.SetActive(false);
                return;
            }
            ShipHudDeclutter.Hide();
            decluttered = true;
            Show(layout);
            EnterDirectInsideCamera(layout);
        }

        /// <summary>EXIT / Esc: close the cutaway, put the shell, the HUD and the colony camera back.</summary>
        public static void Close() => Close(restoreCamera: true);

        public static void Close(bool restoreCamera)
        {
            if (Instance == null || Instance.target == null) { if (BuildingInterior3D.Open != null) BuildingInterior3D.Open.SetOpen(false, null); return; }
            Instance.CloseInterior();
            OpenedBySpectate = false;
            if (decluttered) { ShipHudDeclutter.Restore(); decluttered = false; }
            if (restoreCamera && savedCamera.Valid && PlayerInput.Instance != null)
                PlayerInput.Instance.RestoreMainGameCameraPose(savedCamera);
            savedCamera = default;
        }

        /// <summary>
        /// Brian 2026-12-20 (t1403u/t1405u): EXIT (Esc) leaves the interior for good. Ride-along could still be following a
        /// colonist inside this room (Tab, then left-click the same room), and it reopened the room on the next frame.
        /// </summary>
        static void CloseByPlayer()
        {
            Close();
            if (MainGameSpectate.IsActive) MainGameSpectate.Exit(restoreCamera: false);
        }

        public static bool ConsumeEscape()
        {
            if (!IsOpen || PauseMenuUI.IsOpen) return false;
            if (OpenedBySpectate && MainGameSpectate.IsActive) return false; // HGW-183: one Esc leaves ride-along, which closes this room too
            CloseByPlayer();
            return true;
        }

        void CloseInterior()
        {
            RestoreDirectCamOptics();
            lookDragging = false;
            if (interior != null) interior.SetOpen(false, null);
            interior = null;
            target = null;
            enclosedMode = false;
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
                if (t == null) continue;
                if (layout is EmptyBuildingInteriorLayout empty)
                {
                    if (t.Building == MainGameBuildingId.None && empty.Id != MainGameBuildingId.None) continue;
                    // HGW-185: match the tile's building id, or (mines / site buildings) the building standing on the tile.
                    if (empty.Id != MainGameBuildingId.None) { if (t.Building != empty.Id) continue; }
                    else if (!TileHasBuildingNamed(ctrl, i, empty.BuildingName)) continue;
                }
                else if (layout is CommandCenterInteriorLayout && MainGameOutpostHub.IsOutpost)
                {
                    if (t.Building != MainGameBuildingId.CommandPost) continue;
                }
                else
                {
                    if (t.Building != MainGameBuildingId.None)
                    {
                        var id = BuildingInteriorLayouts.For(t.Building);
                        if (id != layout) continue;
                    }
                    else
                    {
                        string bName = b.ResolvedBuildingSO != null ? b.ResolvedBuildingSO.Name : b.name;
                        if (!TileHasBuildingNamed(ctrl, i, bName)) continue;
                    }
                }
                if (!ctrl.TryGetCell(i, out Vector2Int cell)) continue;
                Vector3 w = GameDevTV.RTS.Player.ColonyTileGrid.CellToWorldOnGround(cell);
                float sq = (new Vector2(w.x - p.x, w.z - p.z)).sqrMagnitude;
                if (sq < bestSq) { bestSq = sq; best = i; }
            }
            return best;
        }

        /// <summary>HGW-185: a scene building with this name stands on colony tile <paramref name="tile"/> (within 3 m of its centre).</summary>
        static bool TileHasBuildingNamed(MainGameController ctrl, int tile, string name)
        {
            if (!ctrl.TryGetCell(tile, out Vector2Int cell)) return false;
            Vector3 w = GameDevTV.RTS.Player.ColonyTileGrid.CellToWorldOnGround(cell);
            foreach (var b in FindObjectsByType<BaseBuilding>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (b == null) continue;
                string n = b.ResolvedBuildingSO != null ? b.ResolvedBuildingSO.Name : b.name;
                if (!string.Equals(n, name, System.StringComparison.OrdinalIgnoreCase)) continue;
                Vector3 d = b.transform.position - w;
                if (d.x * d.x + d.z * d.z < 9f) return true;
            }
            return false;
        }

        void EnterDirectInsideCamera(IBuildingInteriorLayout layout)
        {
            var cam = Cam();
            if (cam != null && !savedCamOptics)
            {
                savedNearClip = cam.nearClipPlane;
                savedFov = cam.fieldOfView;
                savedCamOptics = true;
            }
            if (cam != null)
            {
                cam.nearClipPlane = MainGameSpectate.FpNearClip;
                cam.fieldOfView = MainGameSpectate.FpFov;
            }
            // Start inside the enclosed room near the -z edge looking across the room toward +z.
            Vector3 startFloor = layout.ClampWalk(new Vector3(0f, layout.FloorY, -2.35f));
            roomEyeLocal = new Vector3(startFloor.x, layout.FloorY + 1.62f, startFloor.z);
            roomYawDeg = 0f;
            roomPitchDeg = -8f;
            ApplyDirectInsideCamera();
        }

        void RestoreDirectCamOptics()
        {
            if (!savedCamOptics) return;
            var cam = Cam();
            if (cam != null)
            {
                cam.nearClipPlane = savedNearClip;
                cam.fieldOfView = savedFov;
            }
            savedCamOptics = false;
        }

        void ApplyDirectInsideCamera()
        {
            var cam = Cam();
            if (cam == null || interior == null) return;
            // 2026-12-20 (Brian t1396u): keep the left-click interior camera inside the outpost Command Center at eye level.
            if (interior.Layout is GameDevTV.RTS.MainGame.CommandCenterInteriorLayout && GameDevTV.RTS.MainGame.MainGameOutpostHub.IsOutpost)
            {
                Vector3 e = interior.Layout.ClampWalk(new Vector3(roomEyeLocal.x, interior.Layout.FloorY, roomEyeLocal.z));
                roomEyeLocal = new Vector3(e.x, interior.Layout.FloorY + 1.62f, e.z);
            }
            Vector3 eyeWorld = interior.ToWorld(roomEyeLocal);
            Quaternion localRot = Quaternion.Euler(roomPitchDeg, roomYawDeg, 0f);
            cam.transform.SetPositionAndRotation(eyeWorld, interior.Root.rotation * localRot);
        }

        void Update()
        {
            if (target == null) return;
            if (!MainGameController.IsActive || MainMenuUI.IsOpen || GameOverUI.AnyVisible || interior == null
                || target.Progress.State != BuildingProgress.BuildingState.Completed)
            {
                Close(restoreCamera: MainGameController.IsActive);
                return;
            }
            interior.Tick(Cam());
            if (!OpenedBySpectate) ShipHudDeclutter.Enforce();
        }

        void LateUpdate()
        {
            if (!DirectInteriorCameraActive || interior == null || interior.Layout == null) return;
            if (PauseMenuUI.IsOpen || MainMenuUI.IsOpen) return;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            var mouse = Mouse.current;
            var kb = Keyboard.current;

            if (mouse != null)
            {
                if (mouse.rightButton.wasPressedThisFrame && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
                    lookDragging = true;
                else if (!mouse.rightButton.isPressed)
                    lookDragging = false;

                if (lookDragging)
                {
                    Vector2 d = mouse.delta.ReadValue();
                    roomYawDeg = Mathf.Repeat(roomYawDeg + d.x * 0.22f, 360f);
                    roomPitchDeg = Mathf.Clamp(roomPitchDeg - d.y * 0.22f, -55f, 65f);
                }
            }

            if (kb != null)
            {
                float yawInput = (kb.eKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f)
                               - (kb.qKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
                if (Mathf.Abs(yawInput) > 0.01f)
                    roomYawDeg = Mathf.Repeat(roomYawDeg + yawInput * 85f * dt, 360f);

                float pitchInput = (kb.upArrowKey.isPressed ? 1f : 0f) - (kb.downArrowKey.isPressed ? 1f : 0f);
                if (Mathf.Abs(pitchInput) > 0.01f)
                    roomPitchDeg = Mathf.Clamp(roomPitchDeg - pitchInput * 55f * dt, -55f, 65f);

                float fwd = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
                float str = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
                if (Mathf.Abs(fwd) > 0.01f || Mathf.Abs(str) > 0.01f)
                {
                    float rad = roomYawDeg * Mathf.Deg2Rad;
                    Vector3 f = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
                    Vector3 r = new Vector3(Mathf.Cos(rad), 0f, -Mathf.Sin(rad));
                    Vector3 move = (f * fwd + r * str).normalized * (2.4f * dt);
                    Vector3 nextFloor = interior.Layout.ClampWalk(new Vector3(roomEyeLocal.x + move.x, interior.Layout.FloorY, roomEyeLocal.z + move.z));
                    roomEyeLocal = new Vector3(nextFloor.x, interior.Layout.FloorY + 1.62f, nextFloor.z);
                }
            }

            ApplyDirectInsideCamera();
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

            var bar = Panel("InteriorBar", canvasGo.transform, Navy, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-360, 108), new Vector2(360, 196));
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
            b.onClick.AddListener(CloseByPlayer);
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

