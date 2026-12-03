using System;
using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// Planet map (PK item 18 phase 1, approved Brian t678s2514). Opens after Keep Playing on Prologue Complete,
    /// and from the Planet Map button once the terraform chapter runs. Shows the sectors and their specialties,
    /// the shared planet meters (with oxygen), and lets the player found an outpost camp or send it food.
    /// The clock stays paused while it is open and after it closes.
    /// </summary>
    public sealed class MainGamePlanetMapUI : MonoBehaviour
    {
        public static MainGamePlanetMapUI Instance { get; private set; }
        public static bool IsShowing => Instance != null && Instance.panel != null && Instance.panel.activeSelf;

        Canvas canvas;
        GameObject panel;
        GameObject openButton;
        TextMeshProUGUI metersText;
        TextMeshProUGUI detailText;
        TextMeshProUGUI noteText;
        Button foundButton;
        TextMeshProUGUI foundLabel;
        Button supplyButton;
        TextMeshProUGUI supplyLabel;
        Button goButton;
        TextMeshProUGUI goLabel;
        Button recallButton;
        TextMeshProUGUI recallLabel;
        TextMeshProUGUI openLabel;
        readonly List<(Image bg, TextMeshProUGUI label, Outline ring)> tiles = new();
        // Item 18 phases 2–7: planetary projects, trade routes and the planet's look.
        readonly List<(Button button, TextMeshProUGUI label)> projectButtons = new();
        TextMeshProUGUI projectsHeader;
        Button tradeButton;
        TextMeshProUGUI tradeLabel;
        Image mapImage;
        Image northCap;
        Image southCap;
        Image sea;
        int selected = -1;
        bool heldClock;

        static MainGameColony Colony => MainGameController.Instance != null ? MainGameController.Instance.Colony : null;

        public static MainGamePlanetMapUI Ensure()
        {
            if (Instance != null) return Instance;
            if (!Application.isPlaying) return null;
            var go = new GameObject("MainGamePlanetMap_Canvas");
            Instance = go.AddComponent<MainGamePlanetMapUI>();
            Instance.Build();
            return Instance;
        }

        public static void Open()
        {
            var ui = Ensure();
            if (ui == null || Colony == null) return;
            ui.Show();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            var c = Colony;
            bool canOpen = c != null && c.TerraformChapterActive && !c.ContractCancelled;
            if (openButton != null && openButton.activeSelf != (canOpen && !IsShowing))
                openButton.SetActive(canOpen && !IsShowing);
            if (canOpen && openLabel != null)
            {
                string want = c.ActiveCampIndex == 0 ? "Planet Map" : "Planet Map · " + c.ActiveCamp.Def.Name;
                if (openLabel.text != want) openLabel.text = want;
            }
        }

        void Show()
        {
            if (selected < 0)
            {
                // First open: point at the nearest sector the player can expand into.
                var c = Colony;
                for (int i = 0; i < c.PlanetSectors.Count; i++)
                    if (!c.PlanetSectors[i].Founded && c.WhyCannotFoundCamp(i) != "Too far: found a camp in a neighboring sector first.") { selected = i; break; }
                if (selected < 0) selected = 0;
            }
            panel.SetActive(true);
            noteText.text = "";
            var clock = MainGameTimeLapse.Instance;
            if (clock != null && !heldClock) { clock.HoldForBriefing(true); heldClock = true; }
            Refresh();
        }

        public void Close()
        {
            if (!IsShowing) return;
            panel.SetActive(false);
            if (heldClock)
            {
                heldClock = false;
                MainGameTimeLapse.Instance?.ReleaseBriefingHoldStayPaused();
            }
            var c = Colony;
            if (c != null) MainGameHUD.Instance?.Refresh(c);
            MainGameHUD.Instance?.PresentUpgradeIfPending();
        }

        /// <summary>A load replaces the colony: close without touching the clock (the load sets it).</summary>
        public void HideForLoad()
        {
            heldClock = false;
            selected = -1;
            if (panel != null) panel.SetActive(false);
        }

        void Select(int index)
        {
            selected = index;
            noteText.text = "";
            Refresh();
        }

        void Found()
        {
            var c = Colony;
            if (c == null) return;
            var log = new List<string>();
            c.TryFoundCamp(selected, log);
            noteText.text = MainGameUiText.SanitizeForTmp(c.LastPlanetNote);
            Refresh();
        }

        void GoToCamp()
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null) return;
            if (!ctrl.SwitchToCamp(selected, out string why))
            {
                noteText.text = MainGameUiText.SanitizeForTmp(why);
                Refresh();
                return;
            }
            heldClock = false; // the reload restores the clock paused
            panel.SetActive(false);
        }

        void Recall()
        {
            var c = Colony;
            if (c == null) return;
            c.TryRecallColonist(selected, new List<string>());
            noteText.text = MainGameUiText.SanitizeForTmp(c.LastPlanetNote);
            MainGameHUD.Instance?.Refresh(c);
            Refresh();
        }

        void SendSupplies()
        {
            var c = Colony;
            if (c == null) return;
            c.TrySendSupplies(selected, new List<string>());
            noteText.text = MainGameUiText.SanitizeForTmp(c.LastPlanetNote);
            Refresh();
        }

        public void Refresh()
        {
            var c = Colony;
            if (c == null || panel == null) return;
            metersText.text = MainGameUiText.SanitizeForTmp(
                $"Year {c.Year}  ·  Air {c.PlanetAtmosphere:0.000} atm  ·  Oxygen {c.PlanetOxygen:0.00}% ({(c.Breathable ? "breathable" : "not breathable")})  ·  Temp {c.PlanetTemperature:0.0}°C  ·  Water {c.PlanetWater:0.0}%  ·  Plants {c.PlantCover:0.0}%");
            RefreshLook(c);

            for (int i = 0; i < tiles.Count && i < c.PlanetSectors.Count; i++)
            {
                var s = c.PlanetSectors[i];
                var def = s.Def;
                string where = i == c.ActiveCampIndex ? " · YOU ARE HERE" : "";
                string status = s.IsHome ? $"HOME CAMP · {c.CampCrewCount(i)} crew{where}"
                    : s.Founded ? (s.FloodShifts > 0 ? $"OUTPOST · FLOODED{where}"
                        : s.Stalled && i != c.ActiveCampIndex ? $"OUTPOST · {s.Crew.Count} crew · OUT OF FOOD" : $"OUTPOST · {c.CampCrewCount(i)} crew{where}")
                    : c.WhyCannotFoundCamp(i).StartsWith("Too far") ? "Unexplored · too far" : "Unclaimed · can found";
                tiles[i].label.text = MainGameUiText.SanitizeForTmp($"<b>{def.Name}</b>\n{MainGamePlanetData.SpecialtyName(def.Specialty)}\n<size=80%>{status}</size>");
                var baseCol = SpecialtyColor(def.Specialty);
                tiles[i].bg.color = s.Founded ? baseCol : Color.Lerp(baseCol, new Color(0.2f, 0.12f, 0.1f, 1f), 0.45f);
                tiles[i].ring.effectColor = i == selected ? new Color(1f, 0.9f, 0.3f, 1f) : i == c.ActiveCampIndex ? new Color(0.4f, 1f, 0.5f, 1f) : new Color(0f, 0f, 0f, 0.6f);
                tiles[i].ring.effectDistance = i == selected || i == c.ActiveCampIndex ? new Vector2(4f, -4f) : new Vector2(2f, -2f);
            }

            if (selected < 0 || selected >= c.PlanetSectors.Count) selected = 0;
            var sel = c.PlanetSectors[selected];
            bool here = selected == c.ActiveCampIndex;
            string info = $"<b>{sel.Def.Name}</b> — {MainGamePlanetData.SpecialtyName(sel.Def.Specialty)}{(here ? " (you are here)" : "")}\n{sel.Def.Blurb}\n";
            if (sel.Founded)
            {
                string kitText = sel.IsHome ? "" : c.TradeRouteText(selected) + (here ? " (only while you are away; here you play it by hand.) " : " ");
                if (sel.InboxMaterials > 0 || sel.InboxIce > 0) kitText += $"Waiting here: {sel.InboxMaterials} Materials, {sel.InboxIce} ice. ";
                if (sel.FloodShifts > 0)
                    info += $"<color=#f99>Flooded: the sea reached this camp. Half its food was lost; no work or trade for {sel.FloodShifts} more shift{(sel.FloodShifts == 1 ? "" : "s")}.</color>\n";
                if (here)
                    info += $"{c.Roster.Count} crew here. {kitText}Planetary projects take Materials from this camp.";
                else
                {
                    var names = new List<string>();
                    foreach (var cr in sel.Crew) names.Add(cr.name);
                    info += $"{sel.Crew.Count} crew: {string.Join(", ", names)}. Food {sel.Rations} (eats {sel.Crew.Count * 7} a shift).\n{kitText}It runs on its own while you're elsewhere.";
                }
            }
            else
                info += $"Found a camp here: costs {MainGameColony.CampCostText}, taken from the camp you are at.";
            detailText.text = MainGameUiText.SanitizeForTmp(info);

            foundButton.gameObject.SetActive(!sel.Founded);
            if (!sel.Founded)
            {
                string why = c.WhyCannotFoundCamp(selected);
                foundButton.interactable = why.Length == 0;
                foundLabel.text = MainGameUiText.SanitizeForTmp(why.Length == 0 ? "Found camp here" : why);
            }
            bool other = sel.Founded && !here;
            goButton.gameObject.SetActive(other);
            if (other)
            {
                string why = c.WhyCannotSwitchTo(selected);
                goButton.interactable = why.Length == 0;
                goLabel.text = MainGameUiText.SanitizeForTmp(why.Length == 0 ? (sel.IsHome ? "Go home to this camp" : "Go to this camp") : why);
            }
            supplyButton.gameObject.SetActive(other);
            if (other)
            {
                string why = c.WhyCannotSendSupplies(selected);
                supplyButton.interactable = why.Length == 0;
                supplyLabel.text = MainGameUiText.SanitizeForTmp(why.Length == 0 ? $"Send {MainGamePlanetData.SupplyRunRations} rations" : why);
            }
            bool outpost = sel.Founded && !sel.IsHome;
            recallButton.gameObject.SetActive(outpost);
            if (outpost)
            {
                string why = c.WhyCannotRecall(selected);
                recallButton.interactable = why.Length == 0;
                recallLabel.text = MainGameUiText.SanitizeForTmp(why.Length == 0 ? "Recall 1 colonist home" : why);
            }
            RefreshProjects(c, sel, outpost);
        }

        void RefreshProjects(MainGameColony c, MainGamePlanetSector sel, bool outpost)
        {
            int g = c.TerraformMilestone;
            int n = MainGameWorksData.Goals.Length;
            string next = g < n ? c.GoalProgress(g) : "Mars is a living planet.";
            projectsHeader.text = MainGameUiText.SanitizeForTmp(
                $"<b>Goal {Math.Min(g + 1, n)} of {n}:</b> {next}\n<size=85%>Warming target {c.TemperatureTarget:0}°C · polar CO2 left {c.PolarCo2Left:0.0000} atm · "
                + $"loss {c.AtmosphericLossPerShift:0.0000} atm/shift{(c.MagneticShieldOnline ? " (shielded)" : "")} · Materials here {c.GetStock(MainGameResourceId.Minerals)}\n"
                + $"{c.PopulationLine()} · Upgrade Points {c.UpgradePoints} (shared by all camps) · Colony Ledger {MainGameLedger.Points}"
                + (g < n && c.ShiftsSinceGoal < MainGameWorksData.MinShiftsPerGoal ? $" · next goal can count in {MainGameWorksData.MinShiftsPerGoal - c.ShiftsSinceGoal} shift(s)" : "")
                + "\nProject cards for the next goal are also in your hand.</size>");
            for (int i = 0; i < projectButtons.Count; i++)
            {
                var p = (MainGamePlanetProject)i;
                var d = MainGameWorksData.Def(p);
                string why = c.WhyCannotStartProject(p);
                int built = c.Built(p), queued = c.Queued(p);
                string count = d.Max == 1 ? "" : d.Max > 1 ? $" · {built}/{d.Max}" : built > 0 ? $" · {built} so far" : "";
                string building = "";
                foreach (var j in c.WorksJobs) if (j.Project == p) { building = $" · building, {j.ShiftsLeft} shift{(j.ShiftsLeft == 1 ? "" : "s")} left"; break; }
                string state = why.Length == 0 ? $"<color=#9f9>Start: {d.Cost} Materials, {d.Shifts} shifts</color>" : $"<color=#fc9>{why}</color>";
                projectButtons[i].button.interactable = why.Length == 0;
                projectButtons[i].label.text = MainGameUiText.SanitizeForTmp($"<b>{d.Name}</b>{count}{building}\n<size=80%>{d.Effect}. {state}</size>");
            }
            tradeButton.gameObject.SetActive(outpost);
            if (outpost)
                tradeLabel.text = MainGameUiText.SanitizeForTmp(c.TradeRouteText(selected) + "  (click to change)");
        }

        void StartProject(int index)
        {
            var c = Colony;
            if (c == null) return;
            c.TryStartProject((MainGamePlanetProject)index, new List<string>());
            noteText.text = MainGameUiText.SanitizeForTmp(c.LastPlanetNote);
            MainGameHUD.Instance?.Refresh(c);
            Refresh();
        }

        void CycleTrade()
        {
            var c = Colony;
            if (c == null) return;
            c.CycleTradeRoute(selected);
            noteText.text = MainGameUiText.SanitizeForTmp(c.LastPlanetNote);
            Refresh();
        }

        /// <summary>Visible change (phase 6): the disc greens, the caps shrink as CO2 and ice go, and a sea fills the low south.</summary>
        void RefreshLook(MainGameColony c)
        {
            if (mapImage == null) return;
            float look = c.PlanetLook;
            mapImage.color = Color.Lerp(new Color(0.42f, 0.18f, 0.10f, 1f), new Color(0.20f, 0.36f, 0.22f, 1f), look);
            float capLeft = Mathf.Clamp01(c.PolarCo2Left / MainGameWorksData.PolarCo2Reservoir) * 0.5f + Mathf.Clamp01(1f - c.PlanetWater / MainGameWorksData.WaterCap) * 0.5f;
            var capCol = new Color(0.85f, 0.9f, 0.95f, 0.1f + 0.3f * capLeft);
            northCap.color = capCol;
            southCap.color = capCol;
            var srt = sea.rectTransform;
            float h = Mathf.Lerp(0f, 190f, Mathf.Clamp01(c.PlanetWater / MainGameWorksData.WaterCap));
            srt.sizeDelta = new Vector2(srt.sizeDelta.x, h);
            sea.color = new Color(0.15f, 0.35f, 0.65f, h > 0.5f ? 0.55f : 0f);
            var cam = Camera.main;
            if (cam != null && cam.clearFlags == CameraClearFlags.SolidColor)
                cam.backgroundColor = Color.Lerp(new Color(0.55f, 0.36f, 0.28f), new Color(0.45f, 0.62f, 0.82f), look);
        }

        static Color SpecialtyColor(MainGameSectorSpecialty s) => s switch
        {
            MainGameSectorSpecialty.HomeCamp => new Color(0.30f, 0.55f, 0.38f, 1f),
            MainGameSectorSpecialty.PolarIce => new Color(0.62f, 0.74f, 0.84f, 1f),
            MainGameSectorSpecialty.WarmEquator => new Color(0.78f, 0.47f, 0.24f, 1f),
            MainGameSectorSpecialty.MineralHighlands => new Color(0.55f, 0.40f, 0.36f, 1f),
            MainGameSectorSpecialty.LowlandBasin => new Color(0.45f, 0.30f, 0.26f, 1f),
            _ => Color.gray
        };

        void Build()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1350;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            // Small button under Menu (Esc), top right.
            openButton = MakeButton(transform, "Planet Map Button", "Planet Map", new Vector2(1f, 1f), new Vector2(-16f, -68f),
                new Vector2(300f, 40f), new Color(0.15f, 0.32f, 0.5f, 0.95f), Open, 18f, out openLabel).gameObject;
            openButton.SetActive(false);

            panel = new GameObject("Planet Map", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(transform, false);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one; prt.offsetMin = prt.offsetMax = Vector2.zero;
            panel.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);

            var box = new GameObject("Box", typeof(RectTransform), typeof(Image));
            box.transform.SetParent(panel.transform, false);
            var brt = box.GetComponent<RectTransform>();
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0.5f);
            brt.sizeDelta = new Vector2(1180f, 860f);
            brt.anchoredPosition = new Vector2(-330f, 0f);
            box.GetComponent<Image>().color = new Color(0.05f, 0.07f, 0.1f, 0.97f);

            // Planetary projects (item 18 phases 2–5) and the trade route of the selected outpost (phase 7).
            var pbox = new GameObject("Projects", typeof(RectTransform), typeof(Image));
            pbox.transform.SetParent(panel.transform, false);
            var pbrt = pbox.GetComponent<RectTransform>();
            pbrt.anchorMin = pbrt.anchorMax = pbrt.pivot = new Vector2(0.5f, 0.5f);
            pbrt.sizeDelta = new Vector2(620f, 860f);
            pbrt.anchoredPosition = new Vector2(600f, 0f);
            pbox.GetComponent<Image>().color = new Color(0.06f, 0.08f, 0.11f, 0.97f);
            Label(pbox.transform, "Projects Title", "PLANETARY PROJECTS", 26f, FontStyles.Bold, new Vector2(0f, 400f), new Vector2(580f, 36f), TextAlignmentOptions.Center);
            projectsHeader = Label(pbox.transform, "Goal", "", 16f, FontStyles.Normal, new Vector2(0f, 335f), new Vector2(590f, 96f), TextAlignmentOptions.TopLeft);
            projectsHeader.color = new Color(0.8f, 0.92f, 1f, 1f);
            projectsHeader.enableAutoSizing = true;
            projectsHeader.fontSizeMin = 9f;
            projectsHeader.fontSizeMax = 16f;
            for (int i = 0; i < MainGameWorksData.Projects.Length; i++)
            {
                int idx = i;
                var pb = MakeButton(pbox.transform, "Project " + MainGameWorksData.Projects[i].Name + " Button", MainGameWorksData.Projects[i].Name,
                    new Vector2(0.5f, 0.5f), new Vector2(0f, 255f - i * 61f), new Vector2(590f, 57f), new Color(0.16f, 0.24f, 0.32f, 1f), () => StartProject(idx), 15f, out var pl);
                pl.alignment = TextAlignmentOptions.Left;
                projectButtons.Add((pb, pl));
            }
            tradeButton = MakeButton(pbox.transform, "Trade Route Button", "Trade route", new Vector2(0.5f, 0.5f), new Vector2(0f, -385f),
                new Vector2(590f, 54f), new Color(0.38f, 0.3f, 0.14f, 1f), CycleTrade, 15f, out tradeLabel);

            Label(box.transform, "Title", "PLANET MAP — MARS", 32f, FontStyles.Bold, new Vector2(0f, 395f), new Vector2(1100f, 44f), TextAlignmentOptions.Center);
            metersText = Label(box.transform, "Meters", "", 19f, FontStyles.Normal, new Vector2(0f, 350f), new Vector2(1120f, 32f), TextAlignmentOptions.Center);
            metersText.color = new Color(0.75f, 0.9f, 1f, 1f);

            // The planet: a rust-red disc area with latitude bands, sectors laid on top.
            var map = new GameObject("Planet", typeof(RectTransform), typeof(Image));
            map.transform.SetParent(box.transform, false);
            var mrt = map.GetComponent<RectTransform>();
            mrt.anchorMin = mrt.anchorMax = mrt.pivot = new Vector2(0.5f, 0.5f);
            mrt.sizeDelta = new Vector2(1120f, 420f);
            mrt.anchoredPosition = new Vector2(0f, 110f);
            mapImage = map.GetComponent<Image>();
            mapImage.color = new Color(0.42f, 0.18f, 0.10f, 1f);
            northCap = Band(map.transform, 190f, new Color(0.85f, 0.9f, 0.95f, 0.35f));
            southCap = Band(map.transform, -190f, new Color(0.85f, 0.9f, 0.95f, 0.35f));
            Band(map.transform, 0f, new Color(0.65f, 0.32f, 0.16f, 0.5f));
            // The sea rises from the low southern basins as liquid water grows.
            var seaGo = new GameObject("Sea", typeof(RectTransform), typeof(Image));
            seaGo.transform.SetParent(map.transform, false);
            var seaRt = seaGo.GetComponent<RectTransform>();
            seaRt.anchorMin = new Vector2(0f, 0f); seaRt.anchorMax = new Vector2(1f, 0f); seaRt.pivot = new Vector2(0.5f, 0f);
            seaRt.sizeDelta = new Vector2(0f, 0f);
            seaRt.anchoredPosition = Vector2.zero;
            sea = seaGo.GetComponent<Image>();
            sea.color = new Color(0.15f, 0.35f, 0.65f, 0f);
            sea.raycastTarget = false;

            var c = Colony;
            for (int i = 0; i < MainGamePlanetData.Sectors.Length; i++)
            {
                int idx = i;
                var def = MainGamePlanetData.Sectors[i];
                var b = MakeButton(map.transform, "Sector " + def.Name, def.Name, new Vector2(0.5f, 0.5f), def.MapPos,
                    new Vector2(290f, 104f), SpecialtyColor(def.Specialty), () => Select(idx), 19f, out var label);
                var ring = b.gameObject.AddComponent<Outline>();
                tiles.Add((b.GetComponent<Image>(), label, ring));
            }

            detailText = Label(box.transform, "Detail", "", 19f, FontStyles.Normal, new Vector2(0f, -205f), new Vector2(1100f, 150f), TextAlignmentOptions.TopLeft);
            foundButton = MakeButton(box.transform, "Found Camp Button", "Found camp here", new Vector2(0.5f, 0.5f), new Vector2(-370f, -320f),
                new Vector2(360f, 50f), new Color(0.15f, 0.45f, 0.28f, 1f), Found, 18f, out foundLabel);
            goButton = MakeButton(box.transform, "Go To Camp Button", "Go to this camp", new Vector2(0.5f, 0.5f), new Vector2(-370f, -320f),
                new Vector2(360f, 50f), new Color(0.15f, 0.45f, 0.28f, 1f), GoToCamp, 18f, out goLabel);
            supplyButton = MakeButton(box.transform, "Send Supplies Button", "Send rations", new Vector2(0.5f, 0.5f), new Vector2(0f, -320f),
                new Vector2(360f, 50f), new Color(0.2f, 0.36f, 0.5f, 1f), SendSupplies, 18f, out supplyLabel);
            recallButton = MakeButton(box.transform, "Recall Colonist Button", "Recall 1 colonist home", new Vector2(0.5f, 0.5f), new Vector2(370f, -320f),
                new Vector2(360f, 50f), new Color(0.45f, 0.32f, 0.18f, 1f), Recall, 18f, out recallLabel);
            MakeButton(box.transform, "Back To Camp Button", "Close map", new Vector2(0.5f, 0.5f), new Vector2(480f, 395f),
                new Vector2(180f, 44f), new Color(0.3f, 0.3f, 0.34f, 1f), Close, 18f, out _);
            noteText = Label(box.transform, "Note", "", 18f, FontStyles.Italic, new Vector2(0f, -380f), new Vector2(1100f, 40f), TextAlignmentOptions.Center);
            noteText.color = new Color(1f, 0.92f, 0.55f, 1f);

            panel.SetActive(false);
        }

        static Image Band(Transform parent, float y, Color col)
        {
            var go = new GameObject("Band", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0.5f); rt.anchorMax = new Vector2(1f, 0.5f);
            rt.sizeDelta = new Vector2(0f, 40f);
            rt.anchoredPosition = new Vector2(0f, y);
            var img = go.GetComponent<Image>();
            img.color = col;
            img.raycastTarget = false;
            return img;
        }

        static TextMeshProUGUI Label(Transform parent, string name, string text, float size, FontStyles style, Vector2 pos, Vector2 sz, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = sz;
            rt.anchoredPosition = pos;
            var t = go.AddComponent<TextMeshProUGUI>();
            t.text = MainGameUiText.SanitizeForTmp(text);
            t.fontSize = size;
            t.fontStyle = style;
            t.alignment = align;
            t.color = Color.white;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.raycastTarget = false;
            return t;
        }

        static Button MakeButton(Transform parent, string name, string text, Vector2 anchor, Vector2 pos, Vector2 size, Color col,
            UnityEngine.Events.UnityAction onClick, float fontSize, out TextMeshProUGUI label)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            go.GetComponent<Image>().color = col;
            var b = go.GetComponent<Button>();
            if (onClick != null) b.onClick.AddListener(onClick);
            label = Label(go.transform, "Text", text, fontSize, FontStyles.Normal, Vector2.zero, size - new Vector2(12f, 6f), TextAlignmentOptions.Center);
            var lrt = label.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = new Vector2(6f, 3f); lrt.offsetMax = new Vector2(-6f, -3f);
            return b;
        }
    }
}
