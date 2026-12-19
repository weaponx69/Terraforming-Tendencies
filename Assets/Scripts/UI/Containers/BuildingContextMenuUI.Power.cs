using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Units;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI.Containers
{
    /// <summary>
    /// PK item 46 (player power routing) rows in the right-click menu: Link to another grid, the source picker shown while
    /// a cable route is previewed, Power ON/OFF, Priority, Disconnect cable, and Power panel (P).
    /// </summary>
    public partial class BuildingContextMenuUI
    {
        private Button linkButton;
        private TextMeshProUGUI linkLabel; // t771u: "Connect to Ship Grid" on a generator off the ship grid
        private Button powerSwitchButton;
        private TextMeshProUGUI powerSwitchLabel;
        private Button priorityButton;
        private TextMeshProUGUI priorityLabel;
        private Button disconnectButton;
        private TextMeshProUGUI disconnectLabel;
        private Button powerPanelButton;
        // HGW-180 / HGW-188: Apply Best Power Route, Best Power Routing, Disconnect from power / Plug back in, Move.
        private Button applyBestRouteButton;
        private Button routingButton;
        private Button unplugButton;
        private TextMeshProUGUI unplugLabel;
        private Button moveButton;
        private TextMeshProUGUI moveLabel;
        private int pendingMoveTile = -1;
        private readonly List<Button> sourceButtons = new();
        private readonly List<TextMeshProUGUI> sourceLabels = new();
        private List<MainGameColony.PowerSourceOption> sourceOptions = new();
        private bool connectLink;
        private int connectPick = -1;
        private int powerTile = -1;

        void BuildPowerRows(Transform parent, TMP_FontAsset font)
        {
            linkButton = CreateMenuButton(parent, "Link Grid Button", out linkLabel, font);
            linkButton.onClick.AddListener(OnLinkGridClicked);
            linkLabel.text = "Link to another grid";
            linkLabel.color = new Color(1f, 0.85f, 0.25f, 1f);
            linkButton.gameObject.SetActive(false);

            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var b = CreateMenuButton(parent, "Power Source " + i, out var l, font);
                l.fontSize = 13f;
                l.textWrappingMode = TextWrappingModes.Normal;
                b.onClick.AddListener(() => OnSourcePicked(idx));
                b.gameObject.SetActive(false);
                sourceButtons.Add(b);
                sourceLabels.Add(l);
            }

            powerSwitchButton = CreateMenuButton(parent, "Power Switch Button", out powerSwitchLabel, font);
            powerSwitchButton.onClick.AddListener(OnPowerSwitchClicked);
            powerSwitchButton.gameObject.SetActive(false);

            priorityButton = CreateMenuButton(parent, "Power Priority Button", out priorityLabel, font);
            priorityButton.onClick.AddListener(OnPriorityClicked);
            priorityButton.gameObject.SetActive(false);

            disconnectButton = CreateMenuButton(parent, "Disconnect Cable Button", out disconnectLabel, font);
            disconnectButton.onClick.AddListener(OnDisconnectClicked);
            disconnectLabel.color = new Color(1f, 0.55f, 0.45f, 1f);
            disconnectButton.gameObject.SetActive(false);

            applyBestRouteButton = CreateMenuButton(parent, "Apply Best Power Route Button", out var applyBestLabel, font);
            applyBestRouteButton.onClick.AddListener(OnApplyBestRouteClicked);
            applyBestRouteButton.GetComponent<Image>().color = new Color(0.11f, 0.50f, 0.24f, 1f);
            var applyBestOut = applyBestRouteButton.gameObject.AddComponent<Outline>();
            applyBestOut.effectColor = new Color(1f, 0.85f, 0.30f, 0.95f);
            applyBestOut.effectDistance = new Vector2(1.5f, -1.5f);
            applyBestLabel.text = "Apply Best Power Route";
            applyBestLabel.fontStyle = FontStyles.Bold;
            applyBestLabel.color = Color.white;
            applyBestRouteButton.gameObject.SetActive(false);

            routingButton = CreateMenuButton(parent, "Best Power Routing Button", out var routingLabel, font);
            routingButton.onClick.AddListener(OnRoutingClicked);
            routingLabel.text = "Best Power Routing";
            routingLabel.fontStyle = FontStyles.Bold;
            routingLabel.color = new Color(1f, 0.85f, 0.25f, 1f);
            routingButton.gameObject.SetActive(false);

            unplugButton = CreateMenuButton(parent, "Unplug Button", out unplugLabel, font);
            unplugButton.onClick.AddListener(OnUnplugClicked);
            unplugButton.gameObject.SetActive(false);

            moveButton = CreateMenuButton(parent, "Move Power Button", out moveLabel, font);
            moveButton.onClick.AddListener(OnMoveClicked);
            moveLabel.color = new Color(0.55f, 0.85f, 1f, 1f);
            moveLabel.textWrappingMode = TextWrappingModes.Normal;
            moveButton.gameObject.SetActive(false);

            powerPanelButton = CreateMenuButton(parent, "Power Panel Button", out var panelLabel, font);
            powerPanelButton.onClick.AddListener(OnPowerPanelClicked);
            panelLabel.text = "Power panel (P)";
            powerPanelButton.gameObject.SetActive(false);
        }

        void RefreshPowerRows()
        {
            if (linkButton == null) return;
            var col = ConnectColony;
            powerTile = -1;
            if (col != null && target != null && !pickingCrew)
                MainGameController.Instance.TryResolveBuildingTile(target, out powerTile);
            bool idle = col != null && powerTile >= 0 && !pickingCrew && !previewingConnect;
            var id = powerTile >= 0 ? col.Board.At(powerTile).Building : MainGameBuildingId.None;

            // t771u: a generator not on the Starship grid gets a clear one-click "Connect to Ship Grid".
            bool offShip = idle && col.GeneratorOffShipGrid(powerTile);
            bool canLink = idle && col.CanLinkGrid(powerTile);
            // Fix #4: a generator shows the new "Connect Power" row instead of a second "Connect to Ship Grid" row.
            bool genConnect = idle && id != MainGameBuildingId.CommandPost && MainGameData.Get(id).PowerOutput > 0
                && !col.CableJobActive && (col.GeneratorOffShipGrid(powerTile) || canLink);
            linkButton.gameObject.SetActive(canLink && !genConnect);
            if (linkLabel != null)
            {
                linkLabel.text = offShip && canLink ? "Connect to Ship Grid" : "Link to another grid";
                linkLabel.color = offShip && canLink ? new Color(0.45f, 1f, 0.55f, 1f) : new Color(1f, 0.85f, 0.25f, 1f);
            }
            if (idle && connectInfo != null && !previewingConnect)
            {
                string gen = col.GeneratorStatusLine(powerTile);
                if (offShip && !canLink && col.CableJobActive) gen += "\n(A cable crew is busy; connect this generator when it finishes.)";
                if (!string.IsNullOrEmpty(gen))
                {
                    string cur = connectInfo.gameObject.activeSelf ? connectInfo.text : "";
                    if (!cur.Contains(gen))
                    {
                        connectInfo.text = string.IsNullOrEmpty(cur) ? gen : gen + "\n" + cur;
                        connectInfo.gameObject.SetActive(true);
                        FitLabelHeight(connectInfo, connectInfo.GetComponent<LayoutElement>(), 0f, 26f, 4f);
                    }
                }
            }
            // t732u: Link to another grid shows its cable cost and Materials on hand too.
            if (canLink && connectInfo != null && col.PlanPowerLink(powerTile, -1, out var linkPlan, out _))
            {
                string linkCost = "<b>Link: " + col.CableCostLine(linkPlan).Substring("Cable: ".Length) + "</b>";
                string cur = connectInfo.gameObject.activeSelf ? connectInfo.text : "";
                if (!cur.Contains(linkCost))
                {
                    connectInfo.text = string.IsNullOrEmpty(cur) ? linkCost : cur + "\n" + linkCost;
                    connectInfo.gameObject.SetActive(true);
                    FitLabelHeight(connectInfo, connectInfo.GetComponent<LayoutElement>(), 0f, 26f, 4f);
                }
            }

            bool route = idle && col.CanRoutePower(powerTile);
            powerSwitchButton.gameObject.SetActive(route);
            priorityButton.gameObject.SetActive(route);
            if (route)
            {
                bool off = col.PowerSwitchedOff(powerTile);
                string what = id == MainGameBuildingId.CommandPost ? "Ship rooms" : "Power";
                powerSwitchLabel.text = off ? $"{what}: OFF (click to switch on)" : $"{what}: ON (click to switch off)";
                powerSwitchLabel.color = off ? new Color(1f, 0.6f, 0.5f, 1f) : new Color(0.6f, 1f, 0.65f, 1f);
                priorityLabel.text = $"Priority: {MainGameColony.PriorityText(col.PowerPriorityOf(powerTile))} (click to change)";
            }

            bool cable = idle && id == MainGameBuildingId.PowerCable;
            disconnectButton.gameObject.SetActive(cable);
            if (cable)
            {
                bool ok = col.CanDisconnectCable(powerTile, out string why);
                disconnectButton.interactable = ok;
                disconnectLabel.text = ok
                    ? $"Disconnect cable (+{MainGameColony.CableRunRefund(col.CableRunAt(powerTile).Count)} Materials)"
                    : "Can't disconnect: " + why;
            }

            // HGW-180: any power building (not only cable tiles) can be disconnected, moved, or plugged back in.
            bool endpoint = idle && id != MainGameBuildingId.PowerCable && id != MainGameBuildingId.CommandPost
                && MainGameColony.IsPowerEndpointId(id);
            bool canUnplug = endpoint && col.CanUnplugBuilding(powerTile);
            bool isUnplugged = endpoint && col.IsUnplugged(powerTile);
            unplugButton.gameObject.SetActive(canUnplug || isUnplugged);
            if (canUnplug || isUnplugged)
            {
                unplugLabel.text = canUnplug ? "Disconnect from power" : "Plug back in";
                unplugLabel.color = canUnplug ? new Color(1f, 0.55f, 0.45f, 1f) : new Color(0.6f, 1f, 0.65f, 1f);
            }
            int movePick = -1, moveSpare = 0;
            if (canUnplug && MainGameData.Get(id).NeedsPower) movePick = col.BestMoveGridFor(powerTile, out moveSpare);
            moveButton.gameObject.SetActive(movePick >= 0);
            if (movePick >= 0) moveLabel.text = $"Move to another power source (+{moveSpare} kW spare)";
            string noPower = endpoint ? col.NoPowerShortReason(powerTile) : "";
            bool showRouting = endpoint
                && ((noPower.Length > 0 && noPower != "SWITCHED OFF") || col.GeneratorOffShipGrid(powerTile) || isUnplugged);
            routingButton.gameObject.SetActive(showRouting);
            if (applyBestRouteButton != null)
                applyBestRouteButton.gameObject.SetActive(showRouting && col.HasBestPowerRouteFix(powerTile));

            powerPanelButton.gameObject.SetActive(idle
                && (id == MainGameBuildingId.PowerCable || MainGameColony.IsPowerEndpointId(id)));

            // t732u: keep Confirm's greyed state live while the preview is open (Materials or free builders can change).
            if (previewingConnect && connectPlan != null && col != null && confirmButton != null)
            {
                bool canStart = string.IsNullOrEmpty(col.CablePlanBlocker(connectPlan, connectLink));
                if (confirmButton.interactable != canStart) RefreshConnectPower();
            }

            bool showSources = previewingConnect && connectPlan != null && col != null && sourceOptions.Count > 1;
            var current = showSources ? col.PowerGridAt(connectPlan.Source) : null;
            for (int i = 0; i < sourceButtons.Count; i++)
            {
                bool on = showSources && i < sourceOptions.Count;
                sourceButtons[i].gameObject.SetActive(on);
                if (!on) continue;
                var o = sourceOptions[i];
                bool picked = current != null && col.PowerGridAt(o.GridTile) == current;
                sourceLabels[i].text = (picked ? "<b>> From " : "From ") + $"{o.Label}, {o.Tiles} tiles" + (picked ? "</b>" : "");
                sourceLabels[i].color = picked ? new Color(1f, 0.85f, 0.25f, 1f) : Color.white;
            }
        }

        /// <summary>Plan a line (Connect Power or Link) from the picked grid and show it with Confirm / Cancel.</summary>
        bool BeginPowerPreview(MainGameColony col, bool link, int pick)
        {
            if (col == null || connectTile < 0) return false;
            MainGameCablePlan plan;
            string reason;
            bool ok = link ? col.PlanPowerLink(connectTile, pick, out plan, out reason)
                           : col.PlanConnectPower(connectTile, pick, out plan, out reason);
            if (!ok)
            {
                connectInfo.gameObject.SetActive(true);
                connectInfo.text = reason;
                if (panelRt != null) LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
                return false;
            }
            connectLink = link;
            connectPick = pick;
            connectPlan = plan;
            previewingConnect = true;
            // t732u: remember a route that can't start (Confirm is greyed, so it may never be clicked) for the GUIDE line.
            string previewBlock = col.CablePlanBlocker(plan, link);
            if (!string.IsNullOrEmpty(previewBlock)) col.NoteCableStartFailure(connectTile, link, previewBlock);
            else col.ClearCableNotice();
            sourceOptions = col.PowerSourceOptions(connectTile, link);
            MainGameConnectPowerVisuals.ShowRoute(MainGameController.Instance, plan);
            RefreshConnectPower();
            if (panelRt != null) LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
            return true;
        }


        void OnLinkGridClicked()
        {
            var col = ConnectColony;
            if (col == null || powerTile < 0) return;
            connectTile = powerTile;
            // t771u: from a generator off the ship grid, aim straight at the Starship's grid instead of the nearest grid.
            int pick = -1;
            if (col.GeneratorOffShipGrid(powerTile))
            {
                int ship = col.ShipTile();
                if (ship >= 0 && col.PlanPowerLink(powerTile, ship, out _, out _)) pick = ship;
            }
            BeginPowerPreview(col, true, pick);
        }

        void OnSourcePicked(int idx)
        {
            var col = ConnectColony;
            if (col == null || !previewingConnect || idx < 0 || idx >= sourceOptions.Count) return;
            BeginPowerPreview(col, connectLink, sourceOptions[idx].GridTile);
        }

        void OnPowerSwitchClicked()
        {
            var col = ConnectColony;
            if (col == null || powerTile < 0) return;
            string msg = col.TogglePowerSwitch(powerTile);
            if (!string.IsNullOrEmpty(msg)) GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(msg);
            AfterPowerChange();
        }

        void OnPriorityClicked()
        {
            var col = ConnectColony;
            if (col == null || powerTile < 0) return;
            string msg = col.CyclePowerPriority(powerTile);
            if (!string.IsNullOrEmpty(msg)) GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(msg);
            AfterPowerChange();
        }

        void AfterPowerChange()
        {
            RefreshConnectPower();
            if (panelRt != null) LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
            GameDevTV.RTS.UI.MainGamePowerPanelUI.RefreshNow();
        }

        void OnDisconnectClicked()
        {
            var col = ConnectColony;
            var ctrl = MainGameController.Instance;
            if (col == null || ctrl == null || powerTile < 0) return;
            // Find the cable models while the board still says "Power Cable" (tile lookup matches on the building).
            var run = new HashSet<int>(col.CableRunAt(powerTile));
            var doomed = new List<BaseBuilding>();
            foreach (var b in BaseBuilding.ActiveBuildings)
            {
                if (b == null || !MainGamePowerCableVisuals.IsPowerCableBuilding(b)) continue;
                if (ctrl.TryResolveBuildingTile(b, out int t) && run.Contains(t)) doomed.Add(b);
            }
            var removed = new List<int>();
            bool ok = col.DisconnectCableRun(powerTile, removed, out string message);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(message);
            if (!ok) { AfterPowerChange(); return; }
            Hide();
            foreach (var b in doomed) if (b != null) b.Die();
            MainGameBuildingRegistry.Invalidate();
            MainGamePowerCableVisuals.Refresh(ctrl);
            ctrl.RefreshHandUnlocks();
            GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(col);
            GameDevTV.RTS.UI.MainGamePowerPanelUI.RefreshNow();
        }

        void OnUnplugClicked()
        {
            var col = ConnectColony;
            if (col == null || powerTile < 0) return;
            string msg = col.CanUnplugBuilding(powerTile) ? col.UnplugBuilding(powerTile) : col.PlugBackIn(powerTile);
            if (!string.IsNullOrEmpty(msg)) GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(msg);
            var ctrl = MainGameController.Instance;
            if (ctrl != null) MainGamePowerCableVisuals.Refresh(ctrl);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(col);
            AfterPowerChange();
        }

        void OnMoveClicked()
        {
            var col = ConnectColony;
            if (col == null || powerTile < 0) return;
            BeginMove(col, powerTile, col.BestMoveGridFor(powerTile, out _));
        }

        /// <summary>HGW-180 Move: unplug here, then preview a Connect Power line from the picked grid. Cancel plugs it back in.</summary>
        bool BeginMove(MainGameColony col, int tile, int pick)
        {
            if (col == null || tile < 0 || pick < 0) return false;
            RevertPendingMove();
            if (string.IsNullOrEmpty(col.UnplugBuilding(tile))) return false;
            pendingMoveTile = tile;
            powerTile = tile;
            connectTile = tile;
            if (!BeginPowerPreview(col, false, pick))
            {
                RevertPendingMove();
                return false;
            }
            var ctrl = MainGameController.Instance;
            if (ctrl != null) MainGamePowerCableVisuals.Refresh(ctrl);
            return true;
        }

        /// <summary>A Move preview closed without starting its cable: plug the building back in where it was.</summary>
        void RevertPendingMove()
        {
            if (pendingMoveTile < 0) return;
            int t = pendingMoveTile;
            pendingMoveTile = -1;
            var col = ConnectColony;
            if (col == null) return;
            col.PlugBackIn(t);
            var ctrl = MainGameController.Instance;
            if (ctrl != null) MainGamePowerCableVisuals.Refresh(ctrl);
        }

        void OnApplyBestRouteClicked()
        {
            var ctrl = MainGameController.Instance;
            var col = ConnectColony;
            if (col == null || powerTile < 0) return;
            bool applied = col.ApplyBestPowerRoute(powerTile, out var buildToPlace, out string msg);
            if (ctrl != null) MainGamePowerCableVisuals.Refresh(ctrl);
            GameDevTV.RTS.UI.MainGamePowerPanelUI.RefreshNow();
            if (!string.IsNullOrEmpty(msg)) GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(msg);
            if (!applied && buildToPlace != MainGameBuildingId.None)
            {
                string cardName = MainGameColony.GeneratorCardName(buildToPlace);
                if (BottomBarActionsUI.AdvisorPlayBuildingCard(cardName))
                {
                    Hide();
                    return;
                }
            }
            connectNote = msg;
            AfterPowerChange();
        }

        void OnRoutingClicked()
        {
            int t = powerTile;
            Hide();
            GameDevTV.RTS.UI.MainGamePowerAdvisorUI.OpenRouting(t);
        }

        void OnPowerPanelClicked()
        {
            Hide();
            GameDevTV.RTS.UI.MainGamePowerPanelUI.Toggle();
        }
    }
}
