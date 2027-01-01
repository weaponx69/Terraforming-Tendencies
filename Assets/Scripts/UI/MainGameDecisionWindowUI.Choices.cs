using System;
using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.UI.Containers;
using UnityEngine;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// HGW-407: situation cards only offer choices the player can use. Choices that don't apply are hidden,
    /// blocked ones become the step that unblocks them, and the primary choice is always usable.
    /// </summary>
    public sealed partial class MainGameDecisionWindowUI
    {
        /// <summary>Last choice that did nothing visible, for the playtest driver.</summary>
        public static string LastNoOpChoice = "";
        public static int NoOpChoiceCount;
        /// <summary>Choices hidden on the open card and why, for the playtest driver.</summary>
        public static string HiddenChoices = "";
        public static int HeldCardCount;

        bool holdThisCard;
        string unblockNote = "";
        bool unblockAdded;
        bool remoteCard;

        float routeCheckAt = -10f;
        int routeCheckFocus = int.MinValue;
        bool routeCheckOk;
        MainGameBuildingId routeCheckGen;
        string routeCheckWhy = "";

        static void NoteNoOp(string what, string why)
        {
            NoOpChoiceCount++;
            LastNoOpChoice = what + ": " + (string.IsNullOrEmpty(why) ? "nothing happened" : why);
            Debug.LogWarning("[DecisionWindow] No-op choice " + LastNoOpChoice);
        }

        void ReportFailure(string what, string why)
        {
            NoteNoOp(what, why);
            MainGameHUD.Instance?.PrependNote(string.IsNullOrEmpty(why) ? what + " could not be done right now." : why);
        }

        static void ReturnToCampView()
        {
            if (MainGamePlanetMapUI.IsShowing && MainGamePlanetMapUI.Instance != null) MainGamePlanetMapUI.Instance.Close();
            if (BuildingInteriorView.IsOpen) BuildingInteriorView.Close();
            if (MainGameWarmingPlanUI.IsOpen) MainGameWarmingPlanUI.Instance.Close();
        }

        void CloseForStep(MainGameColony col, bool deferred = true)
        {
            if (routingWindowOpen) { CloseRoutingWindow(); return; }
            col?.CompleteOpenDecisionWindow(deferred);
            CloseModal(releaseClock: true);
        }

        void OpenResearchForEvent(MainGameColony col, bool deferred)
        {
            CloseForStep(col, deferred);
            MainGameHUD.Instance?.EnsureResearchPicker();
            MainGameResearchPickerUI.Instance?.Open();
            if (!MainGameResearchPickerUI.IsOpen) ReportFailure("Research", "The Research screen is not available yet. Build a Science Lab first.");
        }

        void OpenGlobeForEvent(MainGameColony col, string note)
        {
            CloseForStep(col);
            if (!MainGamePlanetMapUI.IsShowing) MainGamePlanetMapUI.Open();
            if (!MainGamePlanetMapUI.IsShowing) { ReportFailure("Globe", "The Globe can't open right now."); return; }
            if (!string.IsNullOrEmpty(note)) MainGameHUD.Instance?.PrependNote(note);
        }

        void SurveyForEvent(MainGameColony col)
        {
            CloseForStep(col, false);
            MainGameIceMarkers.Instance?.EnsureMarkersForActiveObjectives();
            if (MainGamePrologueGlobe.Active) { MainGamePrologueGlobe.OpenForSurvey(col); return; }
            if (col != null && col.TerraformChapterActive)
            {
                if (!MainGamePlanetMapUI.IsShowing) MainGamePlanetMapUI.Open();
                return;
            }
            MainGameHUD.Instance?.BeginDroneScanFromUi();
        }

        static bool CanSurveyNow(MainGameColony col)
        {
            if (col == null || MainGamePrologueGlobe.Searching) return false;
            if (col.TerraformChapterActive) return true;
            return !col.TryExplainSurveyTeamBlock(MainGameSurveyMission.DefaultDays, out _);
        }

        static bool GlobeAvailable(MainGameColony col) => MainGamePrologueGlobe.GlobeLoopActive(col);

        /// <summary>The step that gets the player more Materials, or null when there is none.</summary>
        ChoiceSpec? MaterialsStep(MainGameColony col, int cost, string goal)
        {
            if (col == null || remoteCard) return null;
            int have = col.GetStock(MainGameResourceId.Minerals);
            int need = Mathf.Max(1, cost - have);
            bool producer = col.HasFinishedMaterialsMine() || col.CountFinished(MainGameBuildingId.RegolithProcessor) > 0;
            bool coming = col.MaterialsMineUnderConstruction || col.CountSitesOf(MainGameBuildingId.RegolithProcessor) > 0;
            string why = $"{goal} needs {cost} Materials (have {have}).";
            if (!producer && !coming)
            {
                if (col.HasSurveyedMineralsDeposit() && have >= MainGameData.MineMineralCost
                    && BottomBarActionsUI.CanPlayHandCard("Deep-Core Mining Laser", MainGameBuildingId.None, out _))
                    return new ChoiceSpec
                    {
                        Label = "BUILD MINING LASER FOR MATERIALS",
                        Caption = why + " A Deep-Core Mining Laser makes Materials.",
                        Interactable = true,
                        OnClick = () => ExecuteCardChoice(col, "Deep-Core Mining Laser", "Deep-Core Mining Laser")
                    };
                if (col.CanStartBuildingCardFromEvent(MainGameBuildingId.RegolithProcessor, "Regolith Processor", out _))
                    return new ChoiceSpec
                    {
                        Label = "BUILD REGOLITH PROCESSOR FOR MATERIALS",
                        Caption = why + " A Regolith Processor makes Materials.",
                        Interactable = true,
                        OnClick = () => ExecuteCardChoice(col, "Regolith Processor", "Regolith Processor")
                    };
                if (!col.HasSurveyedMineralsDeposit() && CanSurveyNow(col)
                    && (col.TerraformChapterActive || MainGamePrologueGlobe.Wanted(col) == MainGamePrologueGlobe.Survey.Minerals))
                    return new ChoiceSpec
                    {
                        Label = "SURVEY FOR MINERALS",
                        Caption = why + " Find a Minerals deposit to mine.",
                        Interactable = true,
                        OnClick = () => SurveyForEvent(col)
                    };
            }
            if ((producer || coming) && GlobeAvailable(col))
                return new ChoiceSpec
                {
                    Label = "GATHER MATERIALS ON THE GLOBE",
                    Caption = why + $" Advance time on the Globe to produce {need} more.",
                    Interactable = true,
                    OnClick = () => OpenGlobeForEvent(col, $"Advance time on the Globe to gather {need} more Materials for {goal}.")
                };
            return null;
        }

        ChoiceSpec? ResearchStep(MainGameColony col, MainGameResearchId id, string goal)
        {
            if (col == null || id == MainGameResearchId.None || !col.HudResearchShown) return null;
            if (col.Research.Active == id) return null;
            string name = MainGameResearch.DisplayName(id);
            return new ChoiceSpec
            {
                Label = "OPEN RESEARCH FOR " + name.ToUpperInvariant(),
                Caption = $"{goal} unlocks with {name} research.",
                Interactable = true,
                OnClick = () => OpenResearchForEvent(col, true)
            };
        }

        ChoiceSpec? BuildUnblockStep(MainGameColony col, ChoiceSpec c)
        {
            var id = c.BuildId;
            string goal = string.IsNullOrEmpty(c.BuildName) ? MainGameData.Get(id).DisplayName : c.BuildName;
            var req = MainGameColony.RequiredResearchForBuilding(id);
            if (req != MainGameResearchId.None && !col.Research.IsUnlocked(req)) return ResearchStep(col, req, goal);
            if (id == MainGameBuildingId.Kilopower ? !col.KilopowerInCargo : !col.Unlocked.Contains(id)) return null;
            if (id == MainGameBuildingId.Aquifer && !col.HasOpenSurveyedAquiferDeposit())
            {
                if (!col.AquiferUnderConstruction() && !col.ExtraAquiferHeldByProgression() && CanSurveyNow(col)
                    && (col.TerraformChapterActive || MainGamePrologueGlobe.Wanted(col) == MainGamePrologueGlobe.Survey.SecondIce))
                    return new ChoiceSpec
                    {
                        Label = "SEND SURVEY TEAM",
                        Caption = "No open ice deposit yet. Scan on the Globe to find one.",
                        Interactable = true,
                        OnClick = () => SurveyForEvent(col)
                    };
                return null;
            }
            int cost = col.PlacementCost(id);
            if (cost > col.GetStock(MainGameResourceId.Minerals)) return MaterialsStep(col, cost, goal);
            return null;
        }

        ChoiceSpec ShipFitChoice(MainGameColony col, string label, string caption, bool primary, bool quarters)
        {
            var ch = new ChoiceSpec { Label = label, Caption = caption, Interactable = true, IsPrimary = primary, OnClick = () => OpenStarshipForEvent(col) };
            if (isPreviewMode || col == null) return ch;
            if (remoteCard) return ch;
            int cost = 0;
            if (col.ShipJobActive) { ch.Interactable = false; ch.Caption = "The Starship crew is already fitting another bay."; return ch; }
            if (quarters)
            {
                if (!col.HasCrewQuartersBayToFit()) { ch.Interactable = false; ch.Caption = ""; return ch; }
                cost = MainGameData.CrewQuartersMineralCost;
            }
            else
            {
                int rack = col.HydroRackStateOf(0) == MainGameHydroRackState.ReadyToFit ? 0 : col.HydroRackStateOf(1) == MainGameHydroRackState.ReadyToFit ? 1 : -1;
                if (rack < 0) { ch.Interactable = false; ch.Caption = ""; return ch; }
                cost = MainGameColony.HydroFitCost(rack);
                ch.Caption = $"Opens the Starship interior to fit a Hydroponics Rack ({cost} Materials).";
            }
            int have = col.GetStock(MainGameResourceId.Minerals);
            if (have < cost)
            {
                ch.Interactable = false;
                ch.Caption = $"Need {cost} Materials (have {have}).";
                ch.MaterialsNeeded = cost;
                ch.BuildName = quarters ? "Crew Quarters" : "A Hydroponics Rack";
            }
            return ch;
        }

        bool RouteChoiceUsable(MainGameColony col, int focus, out MainGameBuildingId gen, out string why)
        {
            if (Time.unscaledTime - routeCheckAt > 1.5f || routeCheckFocus != focus)
            {
                routeCheckAt = Time.unscaledTime;
                routeCheckFocus = focus;
                routeCheckOk = col.PreviewBestPowerRoute(focus, out routeCheckGen, out routeCheckWhy);
                if (routeCheckOk && routeCheckGen != MainGameBuildingId.None
                    && !col.CanStartBuildingCardFromEvent(routeCheckGen, MainGameColony.GeneratorCardName(routeCheckGen), out routeCheckWhy))
                    routeCheckOk = false;
            }
            gen = routeCheckGen;
            why = routeCheckWhy;
            return routeCheckOk;
        }

        void PlaceRoutedGenerator(MainGameColony col, MainGameBuildingId gen)
        {
            string name = MainGameColony.GeneratorName(gen);
            string search = MainGameColony.GeneratorCardName(gen);
            if (!col.CanStartBuildingCardFromEvent(gen, search, out string why)) { ReportFailure(name, why); return; }
            ReturnToCampView();
            if (!BottomBarActionsUI.AdvisorPlayBuildingCard(search, gen))
                ReportFailure(name, $"The {name} card can't be placed right now.");
        }

        ChoiceSpec SurveyChoice(MainGameColony col, bool always = false)
        {
            string why = "";
            bool can = true;
            if (!always && !isPreviewMode && col != null && !col.TerraformChapterActive)
            {
                if (MainGamePrologueGlobe.Searching) { can = false; why = "The Survey Team is already out."; }
                else if (col.TryExplainSurveyTeamBlock(MainGameSurveyMission.DefaultDays, out string block) && !string.IsNullOrEmpty(block)) { can = false; why = block; }
            }
            return new ChoiceSpec
            {
                Label = "SEND SURVEY TEAM",
                Caption = can ? "Opens the Globe: click a ? and press SCAN to send the Survey Team out." : why,
                Interactable = can,
                IsPrimary = true,
                OnClick = () => SurveyForEvent(col)
            };
        }

        void KeepOrCloseAfterFailure(MainGameColony col, string what, string msg)
        {
            ReportFailure(what, msg);
            if (currentEntry == null || col.OpenDecisionWindow != currentEntry) { CloseModal(releaseClock: true); return; }
            RefreshOpenWindow(col, currentEntry);
        }

        static MainGameBuildingId BuildingIdForSearch(string search) => search switch
        {
            "Kilopower" => MainGameBuildingId.Kilopower,
            "Solar Array" => MainGameBuildingId.Solar,
            "Windmill" => MainGameBuildingId.WindTurbine,
            "Small Nuclear Reactor" => MainGameBuildingId.SmallReactor,
            "Colony Reactor" => MainGameBuildingId.ColonyReactor,
            "Greenhouse" => MainGameBuildingId.Greenhouse,
            "Waste Recycler" => MainGameBuildingId.WasteRecycler,
            "Habitat" => MainGameBuildingId.Habitat,
            "Atmosphere Processor" => MainGameBuildingId.Oxygen,
            "Water Ice Aquifer" => MainGameBuildingId.Aquifer,
            "Regolith Processor" => MainGameBuildingId.RegolithProcessor,
            _ => MainGameBuildingId.None
        };

        static string BlockedNote(string label, string why)
        {
            string l = label ?? "";
            int cut = l.IndexOf(" (");
            if (cut > 0) l = l.Substring(0, cut);
            l = l.Length > 1 ? l.Substring(0, 1) + l.Substring(1).ToLowerInvariant() : l;
            return $"{l} is unavailable: {why}";
        }

        static bool IsDismissChoice(ChoiceSpec c) => c.IsDeferWarning || c.IsDismiss;

        static bool HoldableKind(MainGameEventCardKind k) =>
            k == MainGameEventCardKind.WaterWarning || k == MainGameEventCardKind.HydroponicsWarning
            || k == MainGameEventCardKind.OxygenWarning || k == MainGameEventCardKind.ColonistsOnTheWay
            || k == MainGameEventCardKind.RivalContest;

        static bool UrgentEnough(MainGameColony col, MainGameDecisionWindowEntry e)
        {
            switch (e.Kind)
            {
                case MainGameEventCardKind.OxygenWarning: return col.O2Runway() * 7.0 < 5.0;
                case MainGameEventCardKind.WaterWarning:
                {
                    float d = col.NetDrinkingWaterDays();
                    if (d < 0f) d = col.DrinkingWaterRunwayWeeks() * 7f;
                    return d < 5f;
                }
                case MainGameEventCardKind.HydroponicsWarning: return col.ActiveFoodRunwayDays() < 6f;
                case MainGameEventCardKind.ColonistsOnTheWay: return e.hasDeadline && e.deadlineHoursLeft < 72f;
                default: return false;
            }
        }

        /// <summary>Drops unusable choices, swaps in the step that unblocks them and makes sure the primary choice works.</summary>
        void SanitizeChoices(MainGameColony col, MainGameDecisionWindowEntry entry, List<ChoiceSpec> choices)
        {
            holdThisCard = false;
            HiddenChoices = "";
            if (col == null || isPreviewMode || entry.Kind == MainGameEventCardKind.CampTrouble) return;
            var kept = new List<ChoiceSpec>(choices.Count);
            var hidden = new List<string>();
            unblockNote = "";
            unblockAdded = false;
            bool primaryLost = false;
            bool anyAction = false;
            foreach (var c in choices) if (c.Interactable && c.OnClick != null && !IsDismissChoice(c)) anyAction = true;

            foreach (var c in choices)
            {
                if (c.Interactable && c.OnClick != null) { kept.Add(c); continue; }
                // Show unaffordable narrative choices as disabled buttons with the Material shortfall.
                if (c.KeepDisabledVisible) { kept.Add(c); continue; }
                hidden.Add(c.Label + (string.IsNullOrEmpty(c.Caption) ? "" : " (" + c.Caption + ")"));
                if (c.IsPrimary) primaryLost = true;
                if (!unblockAdded)
                {
                    ChoiceSpec? step = null;
                    if (c.BuildId != MainGameBuildingId.None) step = BuildUnblockStep(col, c);
                    else if (c.MaterialsNeeded > 0) step = MaterialsStep(col, c.MaterialsNeeded, c.BuildName ?? "This");
                    // A replacement step is offered when it was the main fix or nothing else is left.
                    if (step.HasValue && !anyAction)
                    {
                        var s = step.Value;
                        bool dup = false;
                        foreach (var o in choices) if (o.Interactable && o.Label == s.Label) dup = true;
                        if (!dup)
                        {
                            s.IsPrimary = c.IsPrimary;
                            kept.Add(s);
                            unblockAdded = true;
                            continue;
                        }
                    }
                }
                if (unblockNote.Length == 0 && !string.IsNullOrEmpty(c.Caption) && !c.QuietHide)
                    unblockNote = !string.IsNullOrEmpty(c.BuildName) && (c.Caption.StartsWith("Need ") || c.Caption.StartsWith("Locked "))
                        ? $"{c.BuildName}: {c.Caption}" : c.Caption;
            }

            HiddenChoices = string.Join(" ; ", hidden);
            int actions = 0;
            foreach (var c in kept) if (!IsDismissChoice(c)) actions++;

            if (unblockNote.Length > 0 && !unblockAdded && (actions == 0 || primaryLost))
                bodyText.text += MainGameUiText.SanitizeForTmp("\n\n" + unblockNote);

            if (actions == 0)
            {
                if (HoldableKind(entry.Kind) && !UrgentEnough(col, entry) && !routingWindowOpen)
                {
                    holdThisCard = true;
                    return;
                }
                if (kept.Count == 0)
                    kept.Add(new ChoiceSpec
                    {
                        Label = "GOT IT",
                        Caption = "Closes this card.",
                        Interactable = true,
                        IsDismiss = true,
                        OnClick = () => CloseForStep(col)
                    });
                else if (kept.Count == 1 && kept[0].IsDeferWarning)
                {
                    var d = kept[0];
                    d.IsDeferWarning = false;
                    d.IsDismiss = true;
                    if (d.Label == "KEEP WATCHING FOR NOW") d.Label = "GOT IT";
                    kept[0] = d;
                }
            }

            EnsurePrimary(kept);
            choices.Clear();
            choices.AddRange(kept);
        }

        static void EnsurePrimary(List<ChoiceSpec> list)
        {
            if (list.Count == 0) return;
            int p = -1;
            for (int i = 0; i < list.Count; i++) if (list[i].IsPrimary) { p = i; break; }
            if (p < 0 && list.Exists(x => x.KeepDisabledVisible))
                for (int i = 0; i < list.Count; i++) if (list[i].Interactable && !IsDismissChoice(list[i])) { p = i; break; }
            if (p < 0) for (int i = 0; i < list.Count; i++) if (!IsDismissChoice(list[i])) { p = i; break; }
            if (p < 0) p = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                c.IsPrimary = i == p;
                list[i] = c;
            }
        }
    }
}
