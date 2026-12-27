using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Units;
using GameDevTV.RTS.Utilities;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI.Containers
{
    /// <summary>
    /// Right-click context menu on player buildings: Repair / Demolish.
    /// </summary>
    public partial class BuildingContextMenuUI : MonoBehaviour
    {
        public static BuildingContextMenuUI Instance { get; private set; }

        private BaseBuilding target;
        private RectTransform panelRt;
        private TextMeshProUGUI titleText;
        private Button repairButton;
        private TextMeshProUGUI repairLabel;
        private Button demolishButton;
        private TextMeshProUGUI demolishLabel;
        private Button requestButton;
        private TextMeshProUGUI requestLabel;
        private Button enterShipButton; // PK item 30 (a)
        private Button enterBuildingButton; // HGW-168: Enter Habitat (building cutaway)
        private TextMeshProUGUI enterBuildingLabel;
        private readonly System.Collections.Generic.List<Button> crewTypeButtons = new();
        private TextMeshProUGUI crewReasonInfo;
        private Button crewBackButton;
        private bool pickingCrew;
        // PK 33: Connect Power
        private Button connectButton;
        private TextMeshProUGUI connectLabel;
        private Button confirmButton;
        private TextMeshProUGUI confirmLabel;
        private Button cancelButton;
        private TextMeshProUGUI connectInfo;
        // PK t606u: thawed ground line and the Pile foundation button.
        private TextMeshProUGUI thawInfo;
        private Button pileButton;
        private TextMeshProUGUI pileLabel;
        private int thawTile = -1;
        private MainGameCablePlan connectPlan;
        private int connectTile = -1;
        private bool previewingConnect;
        private string connectNote = ""; // t476u: why Confirm was refused (stays until the menu closes)
        private float nextConnectInfoRefresh;
        private Canvas rootCanvas;
        /// <summary>HGW-306: above every HUD panel/popup (highest is the warming plan at 1365), below the pause menu (1400).</summary>
        public const int ContextMenuSortingOrder = 1390;
        private bool built;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureExists()
        {
            if (GameDevTV.RTS.Utilities.TTFastBoot.InBootScene) return; // web fast boot: the Boot title scene runs no game helpers (replayed when MainGame loads)
            if (Instance != null) return;
            var go = new GameObject(nameof(BuildingContextMenuUI));
            go.AddComponent<BuildingContextMenuUI>();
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
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            PulseRepairSignoffButton();
            TickRegolithBurialMenu(); // HGW-357
            if (!built || panelRt == null || !panelRt.gameObject.activeSelf) return;

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                Hide();
                return;
            }

            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                if (!IsPointerOverMenu())
                    Hide();
            }

            if (target == null)
            {
                Hide();
                return;
            }

            // t476u: keep the cable status line live while the menu is open (walking, off duty, rolling out, done).
            if (!previewingConnect && !pickingCrew && Time.unscaledTime >= nextConnectInfoRefresh)
            {
                nextConnectInfoRefresh = Time.unscaledTime + 0.5f;
                string before = connectInfo != null && connectInfo.gameObject.activeSelf ? connectInfo.text : null;
                bool buttonBefore = connectButton != null && connectButton.gameObject.activeSelf;
                RefreshConnectPower();
                string after = connectInfo != null && connectInfo.gameObject.activeSelf ? connectInfo.text : null;
                if ((before != after || buttonBefore != connectButton.gameObject.activeSelf) && panelRt != null)
                    LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
            }
        }

        public void Show(BaseBuilding building, Vector2 screenPosition)
        {
            if (building == null) return;
            if (building.Owner != Owner.Player1) return;

            EnsureBuilt();
            target = building;

            string name = building.ResolvedBuildingSO != null
                ? building.ResolvedBuildingSO.Name
                : building.name;
            titleText.text = name;

            bool canRepair = building.Progress.State == BuildingProgress.BuildingState.Completed
                && building.CurrentHealth < building.MaxHealth;
            repairButton.gameObject.SetActive(canRepair);
            if (canRepair)
                repairLabel.text = "Repair (2 Mat)";

            int refund = MainGameController.IsActive
                ? MainGameDemolish.EstimateRefund(building)
                : EstimateActsRefund(building);
            demolishLabel.text = refund > 0
                ? MainGameController.IsActive
                    ? $"Demolish (+{refund} materials)"
                    : $"Demolish (+{refund} Mat)"
                : "Demolish";

            RevertPendingMove(); // HGW-180
            pickingCrew = false;
            previewingConnect = false;
            connectLink = false; // item 46
            connectPick = -1;
            connectNote = "";
            MainGameConnectPowerVisuals.ClearRoute();
            // t475u: the Starship can't be demolished; every other building gets Demolish back (a Connect Power
            // preview used to hide it for the rest of the session).
            demolishButton.gameObject.SetActive(CanDemolishTarget());
            RefreshCrewRequestButtons();
            RefreshConnectPower();

            panelRt.gameObject.SetActive(true);
            // Lay out first so PositionNear clamps with this menu's real height (the thaw lines can make it tall).
            LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
            PositionNear(screenPosition);
        }

        /// <summary>Brian 2026-12-20 (t1402u): the open menu's panel, so the HUD hint bar can stay clear of it.</summary>
        public RectTransform OpenPanelRect => panelRt != null && panelRt.gameObject.activeInHierarchy ? panelRt : null;
        public Canvas MenuCanvas => rootCanvas;

        public void Hide()
        {
            RevertPendingMove(); // HGW-180: a Move preview closed without Confirm plugs the building back in
            target = null;
            connectNote = "";
            pickingCrew = false;
            previewingConnect = false;
            MainGameConnectPowerVisuals.ClearRoute();
            if (panelRt != null)
                panelRt.gameObject.SetActive(false);
        }

        private void OnRepairClicked()
        {
            if (target != null)
                target.TryRepair();
            Hide();
        }

        private void OnDemolishClicked()
        {
            if (!CanDemolishTarget()) return;
            var b = target;
            Hide();
            b?.TryDemolish(refund: true);
        }

        /// <summary>t475u: the Starship (Command Post) is never offered Demolish.</summary>
        bool CanDemolishTarget() => target != null && !IsMainGameCommandPost();

        bool IsMainGameCommandPost()
        {
            if (!MainGameController.IsActive || target == null) return false;
            return BuildingSiteRegistry.IsCommandPostBuilding(target.ResolvedBuildingSO)
                || (target.name != null && target.name.IndexOf("Command Post", System.StringComparison.OrdinalIgnoreCase) >= 0);
        }

        void RefreshCrewRequestButtons()
        {
            bool cp = IsMainGameCommandPost();
            if (repairButton != null && pickingCrew) repairButton.gameObject.SetActive(false);
            if (demolishButton != null && pickingCrew) demolishButton.gameObject.SetActive(false);
            if (requestButton != null)
                requestButton.gameObject.SetActive(cp && !pickingCrew);
            if (enterShipButton != null)
                enterShipButton.gameObject.SetActive(cp && !pickingCrew && StarshipCommandPostMesh.UseStarship && !MainGameOutpostHub.IsOutpost && !MainGameStarshipRetirement.StarshipRetired);
            if (enterBuildingButton != null)
            {
                var interiorLayout = pickingCrew ? null : GameDevTV.RTS.UI.BuildingInteriorView.LayoutFor(target);
                enterBuildingButton.gameObject.SetActive(interiorLayout != null);
                if (interiorLayout != null && enterBuildingLabel != null)
                {
                    // HGW-364: Match the building's actual name (e.g. Iron Ore Extractor) when sharing a generic interior layout.
                    string bName = target != null && target.ResolvedBuildingSO != null && !string.IsNullOrEmpty(target.ResolvedBuildingSO.Name)
                        ? target.ResolvedBuildingSO.Name
                        : interiorLayout.MenuName;
                    enterBuildingLabel.text = "Enter " + bName;
                }
            }
            for (int i = 0; i < crewTypeButtons.Count; i++)
            {
                if (crewTypeButtons[i] != null)
                    crewTypeButtons[i].gameObject.SetActive(cp && pickingCrew);
            }
            if (crewReasonInfo != null && (!cp || !pickingCrew))
                crewReasonInfo.gameObject.SetActive(false);
            if (crewBackButton != null)
                crewBackButton.gameObject.SetActive(cp && pickingCrew);
            if (!cp || requestLabel == null) return;

            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null)
            {
                requestButton.interactable = false;
                requestLabel.text = "Request crew";
                return;
            }
            if (!col.ShuttleLanded)
            {
                requestButton.interactable = false;
                requestLabel.text = "Request crew (after the shuttle lands)";
                return;
            }
            if (col.CrewRequestPending)
            {
                string when = $"in about {MainGameColony.SpanText(col.HoursUntilWeekMark(col.CrewRequestArriveWeekMark))}";
                requestButton.interactable = false;
                requestLabel.text = $"{col.CrewRequestName} arriving {when}";
                return;
            }
            requestButton.interactable = true;
            requestLabel.text = $"Request crew ({MainGameData.CrewRequestMaterialsCost} materials)";
            if (pickingCrew) RefreshCrewTypeLabels(col);
        }

        void RefreshCrewTypeLabels(MainGameColony col)
        {
            var types = new[]
            {
                ColonistTrait.Builder, ColonistTrait.Engineer, ColonistTrait.Surveyor,
                ColonistTrait.Scientist, ColonistTrait.Grower, ColonistTrait.Hauler, ColonistTrait.Generalist
            };
            var reasons = new string[types.Length];
            var counts = new System.Collections.Generic.Dictionary<string, int>();
            for (int i = 0; i < types.Length; i++)
            {
                reasons[i] = col.CrewRequestRefusal(types[i]) ?? "";
                if (reasons[i].Length > 0)
                {
                    counts.TryGetValue(reasons[i], out int c);
                    counts[reasons[i]] = c + 1;
                }
            }
            string sharedReason = "";
            int bestCount = 0;
            foreach (var kv in counts)
            {
                if (kv.Value >= 2 && kv.Value > bestCount)
                {
                    bestCount = kv.Value;
                    sharedReason = kv.Key;
                }
            }
            if (crewReasonInfo != null)
            {
                bool showNote = sharedReason.Length > 0;
                crewReasonInfo.gameObject.SetActive(showNote);
                if (showNote)
                {
                    crewReasonInfo.text = sharedReason;
                    FitLabelHeight(crewReasonInfo, crewReasonInfo.GetComponent<LayoutElement>(), 0f, 26f, 6f);
                }
            }
            for (int i = 0; i < crewTypeButtons.Count && i < types.Length; i++)
            {
                var btn = crewTypeButtons[i];
                var label = btn.GetComponentInChildren<TextMeshProUGUI>();
                if (label == null) continue;
                var t = types[i];
                string reason = reasons[i];
                string typeName = t.ToString();
                int have = col.ExtraCrewOf(t);
                if (string.IsNullOrEmpty(reason))
                {
                    label.text = $"{typeName} — {MainGameData.CrewRequestMaterialsCost} Mat ({have}/{MainGameData.CrewRequestMaxPerType})";
                    label.color = Color.white;
                }
                else if (reason == sharedReason)
                {
                    label.text = $"{typeName} — unavailable ({have}/{MainGameData.CrewRequestMaxPerType})";
                    label.color = new Color(0.68f, 0.70f, 0.74f, 1f);
                }
                else
                {
                    label.text = $"{typeName} — {reason}";
                    label.color = new Color(0.85f, 0.72f, 0.62f, 1f);
                }
                btn.interactable = string.IsNullOrEmpty(reason);
                var le = btn.GetComponent<LayoutElement>();
                if (le != null)
                {
                    float pref = label.GetPreferredValues(label.text, 240f, 0f).y + 12f;
                    le.preferredHeight = Mathf.Max(34f, Mathf.Ceil(pref));
                }
            }
        }

        MainGameColony ConnectColony => MainGameController.IsActive ? MainGameController.Instance.Colony : null;

        /// <summary>Connect Power button, the progress line, or the route preview with Confirm / Cancel.</summary>
        void RefreshConnectPower()
        {
            if (connectButton == null) return;
            var col = ConnectColony;
            connectTile = -1;
            bool showButton = false, showInfo = false;
            string info = "";
            if (col != null && target != null && !pickingCrew
                && MainGameController.Instance.TryResolveBuildingTile(target, out connectTile))
            {
                if (previewingConnect && connectPlan != null)
                {
                    showInfo = true;
                    var src = col.Board.At(connectPlan.Source).Building;
                    // t732u: cost next to the Materials on hand, and why Confirm can't start (kept while the preview is open).
                    string blocked = col.CablePlanBlocker(connectPlan, connectLink);
                    info = $"<b>{col.CableCostLine(connectPlan)} · {MainGameWalk.DurationText(connectPlan.Seconds)} of work</b>\n"
                        + (string.IsNullOrEmpty(blocked) ? "" : $"<color=#FF6B5A><b>{blocked}</b></color>\n")
                        + $"A crew of {MainGameColony.ConnectPowerCrewSize} builders walks out and rolls the cable out at {MainGameColony.CableSpoolMetersPerSecond:0.#} m/s, starting at the {MainGameData.Get(src).DisplayName}. The route is the yellow line."
                        + (connectPlan.CampOnly ? "\nNo generator yet, so this ties to the Command Post's camp power." : "")
                        + (connectLink ? "\nWhen it is done, both grids share their power." : "");
                }
                else if (col.TryGetCableProgress(connectTile, out int laid, out int total))
                {
                    showInfo = true;
                    info = col.CableProgressTextFor(connectTile);
                }
                else if (col.NeedsPowerConnection(connectTile))
                {
                    showButton = true;
                    // The Starship also shows its battery line (other buildings return nothing here).
                    info = col.ConnectPowerMenuHint(connectTile);
                    showInfo = !string.IsNullOrEmpty(info);
                    // t732u: show the cable cost before the player opens the route preview.
                    if (col.PlanConnectPower(connectTile, out var menuPlan, out _))
                    {
                        string costLine = "<b>" + col.CableCostLine(menuPlan) + "</b>";
                        info = string.IsNullOrEmpty(info) ? costLine : info + "\n" + costLine;
                        showInfo = true;
                    }
                }
                else if (GeneratorConnectPowerOffered(col, connectTile))
                {
                    // Fix #4 (Brian 2026-12-19): generators (Kilopower, Solar Array, Windmill, reactors) get Connect Power on
                    // their own right-click menu, to cable them to the Command Center / Ship Grid or another grid.
                    showButton = true;
                }
                else
                {
                    // PK 33: when already in reach (or still building), say so — do not hide quietly.
                    info = col.ConnectPowerMenuHint(connectTile);
                    showInfo = !string.IsNullOrEmpty(info);
                }
                if (!previewingConnect && !string.IsNullOrEmpty(connectNote))
                {
                    showInfo = true;
                    info = string.IsNullOrEmpty(info) || info == connectNote ? connectNote : connectNote + "\n" + info;
                }
            }
            connectButton.gameObject.SetActive(showButton && !previewingConnect);
            connectInfo.gameObject.SetActive(showInfo);
            if (showInfo)
            {
                connectInfo.text = info;
                FitLabelHeight(connectInfo, connectInfo.GetComponent<LayoutElement>(), 0f, 26f, 4f); // t732u: long cost/refusal lines
            }
            confirmButton.gameObject.SetActive(previewingConnect);
            cancelButton.gameObject.SetActive(previewingConnect);
            if (previewingConnect && connectPlan != null)
            {
                // t732u: grey out Confirm when the cable can't start, and say why.
                string blocked = col != null ? col.CablePlanBlocker(connectPlan, connectLink) : "";
                bool canStart = string.IsNullOrEmpty(blocked);
                confirmButton.interactable = canStart;
                int have = col != null ? col.CableMaterialsOnHand : 0;
                confirmLabel.text = canStart ? $"Confirm — {connectPlan.Cost} Materials"
                    : have < connectPlan.Cost ? $"Can't confirm: need {connectPlan.Cost - have} more Materials"
                    : "Can't confirm yet (see above)";
                confirmLabel.color = canStart ? new Color(0.55f, 1f, 0.6f, 1f) : new Color(0.75f, 0.75f, 0.75f, 1f);
            }
            if (previewingConnect)
            {
                if (repairButton != null) repairButton.gameObject.SetActive(false);
                if (demolishButton != null) demolishButton.gameObject.SetActive(false);
                if (titleText != null) titleText.text = connectLink ? "Link grids" : "Connect Power";
            }
            RefreshPowerRows(); // item 46
            RefreshThaw();
            RefreshRepairSignoff(); // repair sign-off
            RefreshRegolithBurial(); // HGW-357
            RefreshCommandCenterRow(); // outpost Command Center
            RefreshProcessingRow(); // M83 Processing Selector
            RefreshCorporateCatalogRow(); // M87 Corporate Catalog
        }

        /// <summary>PK t606u: after the thaw goal, say whether this building's ground is shifting and offer to pile it.</summary>
        void RefreshThaw()
        {
            if (thawInfo == null || pileButton == null) return;
            var col = ConnectColony;
            thawTile = -1;
            string info = "";
            bool canOffer = false;
            if (col != null && target != null && !pickingCrew && !previewingConnect
                && MainGameController.Instance.TryResolveBuildingTile(target, out int tile))
            {
                thawTile = tile;
                info = col.ThawMenuInfo(tile);
                canOffer = info.Length > 0 && !col.Board.At(tile).Piled;
            }
            thawInfo.gameObject.SetActive(info.Length > 0);
            if (info.Length > 0)
            {
                thawInfo.text = info;
                FitLabelHeight(thawInfo, thawInfo.GetComponent<LayoutElement>(), 0f, 26f, 4f);
            }
            pileButton.gameObject.SetActive(canOffer);
            if (canOffer)
            {
                bool ok = col.CanPileFoundation(thawTile, out string why);
                pileButton.interactable = ok;
                pileLabel.text = ok ? $"Pile foundation ({MainGameThawData.PileMaterials} Mat)" : "Pile foundation: " + why;
                // The refusal reason wraps; grow the button instead of letting the text spill over the lines above and below.
                FitLabelHeight(pileLabel, pileButton.GetComponent<LayoutElement>(), 20f, 34f, 12f);
            }
        }

        /// <summary>
        /// Sets a menu row's preferred height from its wrapped text. The rows used fixed heights, so a long
        /// line ran over its neighbours (ground survey line vs. Pile foundation button, 2026-12-15).
        /// </summary>
        static void FitLabelHeight(TextMeshProUGUI label, LayoutElement row, float labelSideInsets, float minHeight, float verticalPad)
        {
            if (label == null || row == null) return;
            float width = 264f - labelSideInsets; // panel 280 wide, 8 padding each side
            float h = label.GetPreferredValues(label.text, width, 0f).y;
            row.preferredHeight = Mathf.Max(minHeight, Mathf.Ceil(h) + verticalPad);
        }

        void OnPileClicked()
        {
            var col = ConnectColony;
            if (col == null || thawTile < 0) return;
            col.TryPileFoundation(thawTile, out string message);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(message);
            RefreshThaw();
            RefreshRepairSignoff(); // repair sign-off
            RefreshRegolithBurial(); // HGW-357
            RefreshCommandCenterRow(); // outpost Command Center
            RefreshProcessingRow(); // M83 Processing Selector
            RefreshCorporateCatalogRow(); // M87 Corporate Catalog
            if (panelRt != null) LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
        }

        /// <summary>Fix #4: a finished generator that is off the Ship Grid, or can link to another grid.</summary>
        static bool GeneratorConnectPowerOffered(MainGameColony col, int tile)
        {
            if (col == null || tile < 0 || tile >= col.Board.Tiles.Count) return false;
            var t = col.Board.At(tile);
            if (t.Building == MainGameBuildingId.None || t.Building == MainGameBuildingId.CommandPost
                || t.Building == MainGameBuildingId.PowerCable || t.Broken) return false;
            if (MainGameData.Get(t.Building).PowerOutput <= 0) return false;
            if (col.CableJobActive) return false;
            return col.GeneratorOffShipGrid(tile) || col.CanLinkGrid(tile);
        }

        void OnConnectPowerClicked()
        {
            var col = ConnectColony;
            if (col == null || connectTile < 0) return;
            if (GeneratorConnectPowerOffered(col, connectTile))
            {
                // Fix #4: from a generator, run a link cable; aim at the Ship Grid / Command Center when it is off it.
                int pick = -1;
                if (col.GeneratorOffShipGrid(connectTile))
                {
                    int ship = col.ShipTile();
                    if (ship >= 0 && col.PlanPowerLink(connectTile, ship, out _, out _)) pick = ship;
                }
                if (!BeginPowerPreview(col, true, pick) && pick >= 0) BeginPowerPreview(col, true, -1);
                return;
            }
            BeginPowerPreview(col, false, -1); // item 46: same preview, with the source picker
        }

        void OnConnectConfirmClicked()
        {
            var col = ConnectColony;
            if (col == null || connectTile < 0) { Hide(); return; }
            // t732u: re-check first, so a refusal keeps the route preview (and Confirm) on screen with the reason.
            string blockedNow = connectPlan != null ? col.CablePlanBlocker(connectPlan, connectLink) : "";
            if (!string.IsNullOrEmpty(blockedNow))
            {
                connectNote = "Can't start: " + blockedNow;
                col.NoteCableStartFailure(connectTile, connectLink, blockedNow);
                RefreshConnectPower();
                if (panelRt != null) LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
                return;
            }
            bool ok = col.TryStartConnectPower(connectTile, connectPick, connectLink, out string message);
            if (ok) pendingMoveTile = -1; // HGW-180: the moved building's new line is on its way
            GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(message);
            // t476u: never close quietly. A refusal stays on screen with its reason; a start shows the live crew status
            // (the Connect Power button is gone while the job runs, so it can't be confirmed twice).
            connectNote = ok ? "" : "Can't start: " + message;
            ExitConnectPreview();
        }

        void ExitConnectPreview()
        {
            RevertPendingMove(); // HGW-180
            previewingConnect = false;
            connectPlan = null;
            connectLink = false; // item 46
            connectPick = -1;
            sourceOptions.Clear();
            MainGameConnectPowerVisuals.ClearRoute();
            if (target != null && titleText != null)
                titleText.text = target.ResolvedBuildingSO != null ? target.ResolvedBuildingSO.Name : target.name;
            bool canRepair = target != null && target.Progress.State == BuildingProgress.BuildingState.Completed
                && target.CurrentHealth < target.MaxHealth;
            if (repairButton != null) repairButton.gameObject.SetActive(canRepair);
            if (demolishButton != null) demolishButton.gameObject.SetActive(CanDemolishTarget());
            RefreshConnectPower();
            if (panelRt != null) LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
        }

        void OnConnectCancelClicked()
        {
            connectNote = "";
            ExitConnectPreview();
        }

        void OnEnterShipClicked()
        {
            if (!IsMainGameCommandPost()) return;
            Hide();
            MainGameStarshipInteriorUI.Open();
        }

        /// <summary>HGW-168: "Enter Habitat" opens the building's 3D cutaway.</summary>
        void OnEnterBuildingClicked()
        {
            var b = target;
            Hide();
            GameDevTV.RTS.UI.BuildingInteriorView.TryOpen(b);
        }

        void OnRequestCrewClicked()
        {
            if (!IsMainGameCommandPost()) return;
            pickingCrew = true;
            if (titleText != null) titleText.text = "Request crew — pick a type";
            RefreshCrewRequestButtons();
            RefreshConnectPower();
            if (panelRt != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
                ClampPanelOnScreen();
            }
        }

        void OnCrewBackClicked()
        {
            pickingCrew = false;
            if (titleText != null && target != null)
                titleText.text = MainGameOutpostHub.IsOutpost && IsMainGameCommandPost()
                    ? MainGameOutpostHub.HubName
                    : (target.ResolvedBuildingSO != null ? target.ResolvedBuildingSO.Name : target.name);
            RefreshCrewRequestButtons();
            RefreshConnectPower();
            if (panelRt != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
                ClampPanelOnScreen();
            }
        }

        /// <summary>HGW-306: keep the menu above the bottom HUD strip (card hand + camp switcher bar).</summary>
        static float BottomHudMargin(float canvasHeight) => Mathf.Max(8f, canvasHeight * 0.17f);

        /// <summary>Lowest allowed menu bottom; a menu taller than the free area falls back to the plain screen edge.</summary>
        static float BottomClampMin(float canvasHeight, float h)
        {
            float min = -canvasHeight * 0.5f + h + BottomHudMargin(canvasHeight);
            float max = canvasHeight * 0.5f - 8f;
            // HGW-316: pivot is the menu's top, so a min above max pushed the top rows (title, Restart Reactor /
            // Approve Repair) off the top of the screen. Keep the top on screen and let the bottom run long instead.
            return min > max ? max : min;
        }

        void ClampPanelOnScreen()
        {
            if (panelRt == null || rootCanvas == null) return;
            var canvasRt = rootCanvas.transform as RectTransform;
            Vector2 canvasSize = canvasRt != null ? canvasRt.rect.size : new Vector2(Screen.width, Screen.height);
            float w = panelRt.rect.width > 1f ? panelRt.rect.width : panelRt.sizeDelta.x;
            float h = panelRt.rect.height > 1f ? panelRt.rect.height : panelRt.sizeDelta.y;
            Vector2 pos = panelRt.anchoredPosition;
            pos.x = Mathf.Clamp(pos.x, -canvasSize.x * 0.5f + 8f, canvasSize.x * 0.5f - w - 8f);
            pos.y = Mathf.Clamp(pos.y, BottomClampMin(canvasSize.y, h), canvasSize.y * 0.5f - 8f);
            panelRt.anchoredPosition = pos;
        }

        void OnCrewTypeClicked(ColonistTrait trait)
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null) { Hide(); return; }
            bool ok = col.TryRequestCrew(trait, out string message);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(message);
            Hide();
            if (!ok) return;
        }

        static int EstimateActsRefund(BaseBuilding building)
        {
            int cost = ReservedSiteBuildUtility.GetMaterialsCost(building.ResolvedBuildingSO);
            float rate = building.Progress.State == BuildingProgress.BuildingState.Building ? 0.75f : 0.5f;
            return Mathf.Max(0, Mathf.RoundToInt(cost * rate));
        }

        private bool IsPointerOverMenu()
        {
            if (EventSystem.current == null || panelRt == null) return false;
            var ped = new PointerEventData(EventSystem.current)
            {
                position = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero
            };
            var results = new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(ped, results);
            for (int i = 0; i < results.Count; i++)
            {
                if (results[i].gameObject != null
                    && results[i].gameObject.transform.IsChildOf(panelRt))
                    return true;
            }
            return false;
        }

        private void PositionNear(Vector2 screenPosition)
        {
            if (panelRt == null || rootCanvas == null) return;

            Camera cam = null;
            if (rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                cam = rootCanvas.worldCamera != null ? rootCanvas.worldCamera : Camera.main;

            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                rootCanvas.transform as RectTransform,
                screenPosition,
                cam,
                out Vector2 local);

            // Keep menu on-screen.
            float w = panelRt.sizeDelta.x;
            float h = panelRt.sizeDelta.y;
            Vector2 pivotBias = new Vector2(12f, -12f);
            Vector2 pos = local + pivotBias;
            var canvasRt = rootCanvas.transform as RectTransform;
            Vector2 canvasSize = canvasRt != null ? canvasRt.rect.size : new Vector2(Screen.width, Screen.height);
            pos.x = Mathf.Clamp(pos.x, -canvasSize.x * 0.5f + 8f, canvasSize.x * 0.5f - w - 8f);
            pos.y = Mathf.Clamp(pos.y, BottomClampMin(canvasSize.y, h), canvasSize.y * 0.5f - 8f);
            panelRt.anchoredPosition = pos;
        }

        private void EnsureBuilt()
        {
            if (built && panelRt != null) return;
            built = true;

            // Dedicated overlay — never parent to a world-space mark canvas or another UI root.
            rootCanvas = null;
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include))
            {
                if (c != null && c.gameObject.name == "Building Context Menu Canvas"
                    && c.renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    rootCanvas = c;
                    break;
                }
            }
            if (rootCanvas == null)
            {
                var canvasGo = new GameObject("Building Context Menu Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                rootCanvas = canvasGo.GetComponent<Canvas>();
                rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                rootCanvas.sortingOrder = ContextMenuSortingOrder;
                DontDestroyOnLoad(canvasGo);
            }
            // HGW-306: a reused canvas kept whatever order it had; the camp switcher bar (1340), upgrade panel (1300),
            // Planet Map (1350) and decision windows (1360) drew over the right-click menu. Keep it above all HUD
            // panels and popups, and under the pause menu (1400).
            rootCanvas.overrideSorting = true;
            rootCanvas.sortingOrder = ContextMenuSortingOrder;

            TMP_FontAsset font = null;
            foreach (var tmp in Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include))
            {
                if (tmp != null && tmp.font != null)
                {
                    font = tmp.font;
                    break;
                }
            }

            var panelGo = new GameObject("Building Context Menu", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            panelGo.transform.SetParent(rootCanvas.transform, false);
            panelRt = panelGo.GetComponent<RectTransform>();
            panelRt.anchorMin = panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.pivot = new Vector2(0f, 1f);
            panelRt.sizeDelta = new Vector2(220f, 0f);

            var bg = panelGo.GetComponent<Image>();
            bg.color = new Color(0.06f, 0.07f, 0.1f, 0.96f);
            bg.raycastTarget = true;

            var vlg = panelGo.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(8, 8, 8, 8);
            vlg.spacing = 4f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlHeight = true;
            vlg.childControlWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childForceExpandWidth = true;

            var fitter = panelGo.GetComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

            titleText = CreateLabel(panelGo.transform, "Title", font, 16f, FontStyles.Bold);
            titleText.color = new Color(0.85f, 0.92f, 1f, 1f);

            enterShipButton = CreateMenuButton(panelGo.transform, "Enter Ship Button", out var enterShipLabel, font);
            enterShipButton.onClick.AddListener(OnEnterShipClicked);
            enterShipLabel.text = "Enter Ship";
            enterShipLabel.fontStyle = FontStyles.Bold;
            enterShipLabel.color = new Color(1f, 0.82f, 0.25f, 1f);
            enterShipButton.gameObject.SetActive(false);

            enterBuildingButton = CreateMenuButton(panelGo.transform, "Enter Building Button", out enterBuildingLabel, font);
            enterBuildingButton.onClick.AddListener(OnEnterBuildingClicked);
            enterBuildingLabel.text = "Enter Building";
            enterBuildingLabel.fontStyle = FontStyles.Bold;
            enterBuildingLabel.color = new Color(1f, 0.82f, 0.25f, 1f);
            enterBuildingButton.gameObject.SetActive(false);

            repairButton = CreateMenuButton(panelGo.transform, "Repair Button", out repairLabel, font);
            repairButton.onClick.AddListener(OnRepairClicked);

            demolishButton = CreateMenuButton(panelGo.transform, "Demolish Button", out demolishLabel, font);
            demolishButton.onClick.AddListener(OnDemolishClicked);
            demolishLabel.color = new Color(1f, 0.55f, 0.45f, 1f);

            requestButton = CreateMenuButton(panelGo.transform, "Request Crew Button", out requestLabel, font);
            requestButton.onClick.AddListener(OnRequestCrewClicked);
            requestLabel.text = "Request crew";
            requestButton.gameObject.SetActive(false);

            thawInfo = CreateLabel(panelGo.transform, "Thaw Info", font, 13f, FontStyles.Normal);
            thawInfo.textWrappingMode = TextWrappingModes.Normal;
            thawInfo.color = new Color(1f, 0.7f, 0.4f, 1f);
            thawInfo.GetComponent<LayoutElement>().preferredHeight = 40f;
            thawInfo.gameObject.SetActive(false);

            pileButton = CreateMenuButton(panelGo.transform, "Pile Foundation Button", out pileLabel, font);
            pileButton.onClick.AddListener(OnPileClicked);
            pileLabel.color = new Color(1f, 0.8f, 0.45f, 1f);
            pileLabel.textWrappingMode = TextWrappingModes.Normal;
            pileButton.gameObject.SetActive(false);

            connectInfo = CreateLabel(panelGo.transform, "Connect Info", font, 13f, FontStyles.Normal);
            connectInfo.textWrappingMode = TextWrappingModes.Normal;
            connectInfo.color = new Color(1f, 0.9f, 0.5f, 1f);
            connectInfo.GetComponent<LayoutElement>().preferredHeight = 78f;
            connectInfo.gameObject.SetActive(false);

            connectButton = CreateMenuButton(panelGo.transform, "Connect Power Button", out connectLabel, font);
            connectButton.onClick.AddListener(OnConnectPowerClicked);
            connectLabel.text = "Connect Power";
            connectLabel.fontStyle = FontStyles.Bold;
            connectLabel.color = new Color(1f, 0.85f, 0.25f, 1f);
            connectButton.gameObject.SetActive(false);

            BuildPowerRows(panelGo.transform, font); // item 46: link, source picker, switch, priority, disconnect, panel
            BuildRepairSignoffRows(panelGo.transform, font); // repair sign-off
            BuildRegolithBurialRows(panelGo.transform, font); // HGW-357 regolith burial
            BuildCommandCenterRow(panelGo.transform, font); // outpost Command Center
            BuildProcessingRow(panelGo.transform, font); // M83 Processing Selector
            BuildCorporateCatalogRow(panelGo.transform, font); // M87 Corporate Catalog

            confirmButton = CreateMenuButton(panelGo.transform, "Confirm Connect Button", out confirmLabel, font);
            confirmButton.onClick.AddListener(OnConnectConfirmClicked);
            confirmLabel.text = "Confirm";
            confirmLabel.fontStyle = FontStyles.Bold;
            confirmLabel.color = new Color(0.55f, 1f, 0.6f, 1f);
            confirmButton.gameObject.SetActive(false);

            cancelButton = CreateMenuButton(panelGo.transform, "Cancel Connect Button", out var cancelLabel, font);
            cancelButton.onClick.AddListener(OnConnectCancelClicked);
            cancelLabel.text = "Cancel";
            cancelButton.gameObject.SetActive(false);

            crewReasonInfo = CreateLabel(panelGo.transform, "Crew Reason Info", font, 12.5f, FontStyles.Normal);
            crewReasonInfo.textWrappingMode = TextWrappingModes.Normal;
            crewReasonInfo.color = new Color(1f, 0.78f, 0.45f, 1f);
            crewReasonInfo.gameObject.SetActive(false);

            var types = new[]
            {
                ColonistTrait.Builder, ColonistTrait.Engineer, ColonistTrait.Surveyor,
                ColonistTrait.Scientist, ColonistTrait.Grower, ColonistTrait.Hauler, ColonistTrait.Generalist
            };
            crewTypeButtons.Clear();
            foreach (var t in types)
            {
                var type = t;
                var btn = CreateMenuButton(panelGo.transform, "Request " + t, out var lbl, font);
                lbl.text = t.ToString();
                lbl.textWrappingMode = TextWrappingModes.Normal;
                lbl.fontSize = 13.5f;
                btn.onClick.AddListener(() => OnCrewTypeClicked(type));
                btn.gameObject.SetActive(false);
                crewTypeButtons.Add(btn);
            }

            crewBackButton = CreateMenuButton(panelGo.transform, "Crew Back Button", out var backLabel, font);
            backLabel.text = "← Back";
            backLabel.color = new Color(0.75f, 0.85f, 1f, 1f);
            crewBackButton.onClick.AddListener(OnCrewBackClicked);
            crewBackButton.gameObject.SetActive(false);

            panelRt.sizeDelta = new Vector2(280f, 0f);
            panelGo.SetActive(false);
        }

        private static TextMeshProUGUI CreateLabel(Transform parent, string name, TMP_FontAsset font, float size, FontStyles style)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().preferredHeight = 26f;
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static Button CreateMenuButton(Transform parent, string name, out TextMeshProUGUI label, TMP_FontAsset font)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().preferredHeight = 34f;
            var img = go.GetComponent<Image>();
            img.color = new Color(0.14f, 0.16f, 0.2f, 1f);
            var btn = go.GetComponent<Button>();
            var colors = btn.colors;
            colors.highlightedColor = new Color(0.22f, 0.28f, 0.36f, 1f);
            colors.pressedColor = new Color(0.1f, 0.12f, 0.16f, 1f);
            btn.colors = colors;

            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(go.transform, false);
            var lrt = labelGo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(10f, 0f);
            lrt.offsetMax = new Vector2(-10f, 0f);
            label = labelGo.AddComponent<TextMeshProUGUI>();
            if (font != null) label.font = font;
            label.fontSize = 15f;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.color = Color.white;
            label.raycastTarget = false;
            return btn;
        }
    }
}
