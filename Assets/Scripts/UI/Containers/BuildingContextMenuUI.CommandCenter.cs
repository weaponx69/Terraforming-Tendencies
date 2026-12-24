using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI.Containers
{
    /// <summary>
    /// Outpost Command Center (Brian 2026-12-18) + PR B Command Post "Request Supplies" (M79, Brian 2026-12-19):
    /// on an outpost camp the hub is a landing pad, not a Starship. Its right-click menu is titled "Outpost Landing Pad"
    /// and offers Build Command Center + Request Supplies from Home Base (Food, Materials, Water, Fuel); once built it
    /// reads "Command Center" and also offers building/upgrading Hydroponics Racks directly.
    /// </summary>
    public partial class BuildingContextMenuUI
    {
        Button commandCenterButton;
        TextMeshProUGUI commandCenterLabel;
        Button outpostHydroButton;
        TextMeshProUGUI outpostHydroLabel;

        // PR B (Item 74 / M79): Command Post "Request Supplies" toggle + 4 one-click bundle buttons.
        Button requestSuppliesToggle;
        TextMeshProUGUI requestSuppliesToggleLabel;
        readonly Button[] supplyKindButtons = new Button[4];
        readonly TextMeshProUGUI[] supplyKindLabels = new TextMeshProUGUI[4];
        bool pickingSupplies;
        object lastSupplyTarget;

        // Fix #8 (Brian 2026-12-19): "Request Crew from Home Base" toggle + one button per role.
        Button requestCrewToggle;
        TextMeshProUGUI requestCrewToggleLabel;
        readonly Button[] crewRoleButtons = new Button[MainGameColony.CrewRequestRoles.Length];
        readonly TextMeshProUGUI[] crewRoleLabels = new TextMeshProUGUI[MainGameColony.CrewRequestRoles.Length];
        bool pickingCrewRoles;

        static readonly (MainGameSupplyKind kind, string title)[] SupplyRows =
        {
            (MainGameSupplyKind.Materials, "Materials"),
            (MainGameSupplyKind.Rations, "Food"),
            (MainGameSupplyKind.Water, "Water"),
            (MainGameSupplyKind.Fuel, "Fuel"),
        };

        void BuildCommandCenterRow(Transform parent, TMP_FontAsset font)
        {
            commandCenterButton = CreateMenuButton(parent, "Build Command Center Button", out commandCenterLabel, font);
            commandCenterButton.onClick.AddListener(OnBuildCommandCenterClicked);
            commandCenterLabel.fontStyle = FontStyles.Bold;
            commandCenterLabel.color = new Color(1f, 0.82f, 0.35f, 1f);
            commandCenterButton.gameObject.SetActive(false);
            commandCenterButton.transform.SetSiblingIndex(1);

            outpostHydroButton = CreateMenuButton(parent, "Outpost Hydroponics Button", out outpostHydroLabel, font);
            outpostHydroButton.onClick.AddListener(OnOutpostHydroClicked);
            outpostHydroLabel.fontStyle = FontStyles.Bold;
            outpostHydroLabel.fontSize = 13.5f;
            outpostHydroLabel.textWrappingMode = TextWrappingModes.Normal;
            outpostHydroLabel.color = new Color(0.55f, 0.95f, 0.65f, 1f);
            outpostHydroButton.gameObject.SetActive(false);
            outpostHydroButton.transform.SetSiblingIndex(2);

            requestSuppliesToggle = CreateMenuButton(parent, "Request Supplies Button", out requestSuppliesToggleLabel, font);
            requestSuppliesToggle.onClick.AddListener(OnToggleRequestSupplies);
            requestSuppliesToggleLabel.fontStyle = FontStyles.Bold;
            requestSuppliesToggleLabel.fontSize = 13.5f;
            requestSuppliesToggleLabel.textWrappingMode = TextWrappingModes.Normal;
            requestSuppliesToggleLabel.color = new Color(0.62f, 0.90f, 1f, 1f);
            requestSuppliesToggle.gameObject.SetActive(false);
            requestSuppliesToggle.transform.SetSiblingIndex(3);

            for (int i = 0; i < SupplyRows.Length; i++)
            {
                var kind = SupplyRows[i].kind;
                var btn = CreateMenuButton(parent, "Request " + SupplyRows[i].title + " Button", out var lab, font);
                btn.onClick.AddListener(() => OnRequestSupplyKindClicked(kind));
                lab.fontSize = 12.5f;
                lab.textWrappingMode = TextWrappingModes.Normal;
                lab.color = new Color(0.88f, 0.96f, 1f, 1f);
                btn.gameObject.SetActive(false);
                btn.transform.SetSiblingIndex(4 + i);
                supplyKindButtons[i] = btn;
                supplyKindLabels[i] = lab;
            }

            requestCrewToggle = CreateMenuButton(parent, "Request Crew Button", out requestCrewToggleLabel, font);
            requestCrewToggle.onClick.AddListener(OnToggleRequestCrew);
            requestCrewToggleLabel.fontStyle = FontStyles.Bold;
            requestCrewToggleLabel.fontSize = 13.5f;
            requestCrewToggleLabel.textWrappingMode = TextWrappingModes.Normal;
            requestCrewToggleLabel.color = new Color(1f, 0.86f, 0.55f, 1f);
            requestCrewToggle.gameObject.SetActive(false);
            requestCrewToggle.transform.SetSiblingIndex(8);

            for (int i = 0; i < crewRoleButtons.Length; i++)
            {
                var role = MainGameColony.CrewRequestRoles[i];
                var btn = CreateMenuButton(parent, "Request Crew " + MainGameColony.CrewRoleName(role) + " Button", out var lab, font);
                btn.onClick.AddListener(() => OnRequestCrewRoleClicked(role));
                lab.fontSize = 12.5f;
                lab.textWrappingMode = TextWrappingModes.Normal;
                lab.color = new Color(1f, 0.95f, 0.84f, 1f);
                btn.gameObject.SetActive(false);
                btn.transform.SetSiblingIndex(9 + i);
                crewRoleButtons[i] = btn;
                crewRoleLabels[i] = lab;
            }
        }

        void RefreshCommandCenterRow()
        {
            if (commandCenterButton == null) return;
            if (!ReferenceEquals(target, lastSupplyTarget))
            {
                pickingSupplies = false;
                pickingCrewRoles = false;
                lastSupplyTarget = target;
            }
            bool hub = IsMainGameCommandPost() && MainGameOutpostHub.IsOutpost && !pickingCrew && !previewingConnect;
            if (hub && titleText != null) titleText.text = MainGameOutpostHub.HubName;

            bool offerCc = hub && !MainGameOutpostHub.CommandCenterBuilt;
            commandCenterButton.gameObject.SetActive(offerCc);
            if (offerCc)
            {
                string why = MainGameOutpostHub.WhyCannotBuildCommandCenter();
                commandCenterButton.interactable = why.Length == 0;
                commandCenterLabel.text = why.Length == 0
                    ? $"Deploy Inflatable Command Center ({MainGameOutpostHub.CommandCenterCost} Materials)"
                    : "Deploy Command Center: " + why;
            }

            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            RefreshRequestSuppliesRows(hub, col);
            RefreshRequestCrewRows(hub, col);

            if (outpostHydroButton == null) return;
            bool showHydro = hub && MainGameOutpostHub.CommandCenterBuilt && col != null;
            if (!showHydro)
            {
                outpostHydroButton.gameObject.SetActive(false);
                return;
            }

            int fitRack = -1;
            for (int r = 0; r < MainGameColony.HydroRackCount; r++)
                if (col.HydroRackStateOf(r) == MainGameHydroRackState.ReadyToFit) { fitRack = r; break; }

            if (col.HydroJobActive)
            {
                int job = col.HydroJobRack();
                outpostHydroButton.gameObject.SetActive(true);
                outpostHydroButton.interactable = false;
                outpostHydroLabel.text = $"Fitting Hydroponics Rack {job + 1} ({col.HydroRackWeeksDoneOf(job)}/{col.HydroRackWeeksTotalOf(job)} crew-h)";
                return;
            }

            if (fitRack >= 0)
            {
                int cost = MainGameColony.HydroFitCost(fitRack);
                int have = col.GetStock(MainGameResourceId.Minerals);
                bool canAfford = have >= cost && !col.ShipJobActive;
                outpostHydroButton.gameObject.SetActive(true);
                outpostHydroButton.interactable = canAfford;
                string suffix = fitRack == 0 ? "" : $" #{fitRack + 1}";
                outpostHydroLabel.text = canAfford
                    ? $"Build Hydroponics Rack{suffix} ({cost} Mat)"
                    : $"Build Hydroponics Rack{suffix} (need {cost} Mat)";
                return;
            }

            int upRack = -1;
            for (int r = 0; r < MainGameColony.HydroRackCount; r++)
                if (col.CanUpgradeHydroRack(r)) { upRack = r; break; }

            if (upRack >= 0)
            {
                int cost = MainGameColony.HydroUpgradeCost(col.HydroRackLevelOf(upRack));
                int have = col.GetStock(MainGameResourceId.Minerals);
                bool canAfford = have >= cost && !col.ShipJobActive;
                outpostHydroButton.gameObject.SetActive(true);
                outpostHydroButton.interactable = canAfford;
                outpostHydroLabel.text = canAfford
                    ? $"Upgrade Hydroponics Rack {upRack + 1} ({cost} Materials)"
                    : $"Upgrade Hydroponics Rack {upRack + 1} (need {cost} Mat, have {have})";
                return;
            }

            outpostHydroButton.gameObject.SetActive(false);
        }

        void RefreshRequestSuppliesRows(bool hub, MainGameColony col)
        {
            if (requestSuppliesToggle == null) return;
            bool show = hub && col != null && col.TerraformChapterActive && col.FoundedCampCount >= 2;
            requestSuppliesToggle.gameObject.SetActive(show);
            if (!show)
            {
                pickingSupplies = false;
                for (int i = 0; i < supplyKindButtons.Length; i++)
                    if (supplyKindButtons[i] != null) supplyKindButtons[i].gameObject.SetActive(false);
                return;
            }

            int incoming = col.IncomingConvoyCount(col.ActiveCampIndex);
            string tag = incoming > 0 ? $" ({incoming} convoy{(incoming == 1 ? "" : "s")} en route)" : "";
            requestSuppliesToggle.interactable = true;
            requestSuppliesToggleLabel.text = pickingSupplies
                ? $"Hide Supply Bundles{tag}"
                : $"Request Supplies from Home Base{tag}";

            for (int i = 0; i < SupplyRows.Length; i++)
            {
                var btn = supplyKindButtons[i];
                var lab = supplyKindLabels[i];
                if (btn == null) continue;
                btn.gameObject.SetActive(pickingSupplies);
                if (!pickingSupplies) continue;

                var kind = SupplyRows[i].kind;
                string why = col.WhyCannotRequestSupplies(kind, out _, out string preview);
                btn.interactable = why.Length == 0;
                lab.text = why.Length == 0
                    ? $"{SupplyRows[i].title}: {preview}"
                    : $"{SupplyRows[i].title}: {why}";
            }
        }

        void OnToggleRequestSupplies()
        {
            pickingSupplies = !pickingSupplies;
            if (pickingSupplies) pickingCrewRoles = false;
            RefreshCommandCenterRow();
        }

        void OnRequestSupplyKindClicked(MainGameSupplyKind kind)
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null) { Hide(); return; }
            bool ok = col.TryRequestSupplies(kind, new List<string>());
            GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(col.LastPlanetNote);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(col);
            if (ok)
            {
                pickingSupplies = false;
                Hide();
            }
            else
            {
                RefreshCommandCenterRow();
            }
        }


        void RefreshRequestCrewRows(bool hub, MainGameColony col)
        {
            if (requestCrewToggle == null) return;
            bool show = hub && col != null && col.TerraformChapterActive && col.FoundedCampCount >= 2 && col.ActiveCampIndex != 0;
            requestCrewToggle.gameObject.SetActive(show);
            if (!show)
            {
                pickingCrewRoles = false;
                for (int i = 0; i < crewRoleButtons.Length; i++)
                    if (crewRoleButtons[i] != null) crewRoleButtons[i].gameObject.SetActive(false);
                return;
            }

            int outpost = col.ActiveCampIndex;
            int incoming = col.IncomingCrewCount(outpost);
            string tag = incoming > 0 ? $" ({incoming} on the way)" : "";
            requestCrewToggle.interactable = true;
            requestCrewToggleLabel.text = pickingCrewRoles
                ? $"Hide Crew Roles{tag}"
                : $"Request Crew from Home Base{tag}";

            for (int i = 0; i < crewRoleButtons.Length; i++)
            {
                var btn = crewRoleButtons[i];
                var lab = crewRoleLabels[i];
                if (btn == null) continue;
                btn.gameObject.SetActive(pickingCrewRoles);
                if (!pickingCrewRoles) continue;
                var role = MainGameColony.CrewRequestRoles[i];
                int n = col.HomeIdleCrewOfRole(role);
                string why = col.WhyCannotSendCrew(outpost, role);
                btn.interactable = why.Length == 0;
                string name = MainGameColony.CrewRoleName(role);
                lab.text = why.Length == 0
                    ? $"{name} ({n} idle at Home Base): {col.CrewTransportPreview(outpost)}"
                    : $"{name} ({n} idle at Home Base): {why}";
                // Brian 2026-12-20 (t1402u): rows were a fixed 34 px, so wrapped reasons ran over the next rows.
                FitLabelHeight(lab, btn.GetComponent<LayoutElement>(), 20f, 34f, 10f);
            }
        }

        void OnToggleRequestCrew()
        {
            pickingCrewRoles = !pickingCrewRoles;
            if (pickingCrewRoles) pickingSupplies = false;
            RefreshCommandCenterRow();
        }

        void OnRequestCrewRoleClicked(ColonistTrait role)
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null) { Hide(); return; }
            bool ok = col.TrySendCrewToOutpost(col.ActiveCampIndex, role, new List<string>());
            GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(col.LastPlanetNote);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(col);
            if (ok)
            {
                pickingCrewRoles = false;
                Hide();
            }
            else
            {
                RefreshCommandCenterRow();
            }
        }

        void OnBuildCommandCenterClicked()
        {
            bool ok = MainGameOutpostHub.TryBuildCommandCenter(out string message);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(message);
            if (ok) Hide();
            else RefreshCommandCenterRow();
        }

        void OnOutpostHydroClicked()
        {
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (col == null) { Hide(); return; }

            for (int r = 0; r < MainGameColony.HydroRackCount; r++)
            {
                if (col.HydroRackStateOf(r) == MainGameHydroRackState.ReadyToFit)
                {
                    bool ok = col.TryStartHydroRackFit(r, out string reason);
                    string msg = ok
                        ? $"Started fitting Hydroponics Rack {r + 1} at {col.ActiveCamp.Def.Name} ({MainGameColony.HydroFitCost(r)} Materials). A builder will fit it, then crew will grow rations."
                        : reason;
                    GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(msg);
                    if (ok) Hide();
                    else RefreshCommandCenterRow();
                    return;
                }
            }

            for (int r = 0; r < MainGameColony.HydroRackCount; r++)
            {
                if (col.CanUpgradeHydroRack(r))
                {
                    bool ok = col.TryStartHydroRackUpgrade(r, out string reason);
                    string msg = ok
                        ? $"Started upgrading Hydroponics Rack {r + 1} at {col.ActiveCamp.Def.Name}."
                        : reason;
                    GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(msg);
                    if (ok) Hide();
                    else RefreshCommandCenterRow();
                    return;
                }
            }
        }
    }
}
