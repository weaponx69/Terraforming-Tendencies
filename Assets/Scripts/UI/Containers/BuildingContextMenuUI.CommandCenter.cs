using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI.Containers
{
    /// <summary>
    /// Outpost Command Center (Brian 2026-12-18): on an outpost camp the hub is a landing pad, not a Starship. Its
    /// right-click menu is titled "Outpost Landing Pad" and offers Build Command Center; once built it reads
    /// "Command Center" and offers building/upgrading Hydroponics Racks directly (since Starship cutaway is disabled
    /// on outposts). Enter Ship is hidden on outposts (see RefreshCrewRequestButtons).
    /// </summary>
    public partial class BuildingContextMenuUI
    {
        Button commandCenterButton;
        TextMeshProUGUI commandCenterLabel;
        Button outpostHydroButton;
        TextMeshProUGUI outpostHydroLabel;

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
        }

        void RefreshCommandCenterRow()
        {
            if (commandCenterButton == null) return;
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

            if (outpostHydroButton == null) return;
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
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
