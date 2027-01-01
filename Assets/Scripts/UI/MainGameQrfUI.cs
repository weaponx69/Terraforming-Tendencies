using System;
using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// HGW-425 UI: compact QRF status chip (top-right, under the Readiness pill), the QRF Teams status panel,
    /// the first-time pulsing "FORM YOUR FIRST QRF" cue, and the DISPATCH QRF alert button on Globe alerts.
    /// Navy studio palette; every element earns its place.
    /// </summary>
    public sealed class MainGameQrfUI : MonoBehaviour
    {
        static MainGameQrfUI instance;
        public static MainGameQrfUI Instance => instance;
        public static bool IsPanelOpen => instance != null && instance.panelOverlay != null && instance.panelOverlay.activeSelf;

        static readonly Color NavyBg = new Color(0.055f, 0.095f, 0.165f, 0.97f);
        static readonly Color CardBg = new Color(0.100f, 0.170f, 0.280f, 0.96f);
        static readonly Color AccentCyan = new Color(0.32f, 0.88f, 1.00f, 1f);
        static readonly Color AccentGold = new Color(1.00f, 0.84f, 0.30f, 1f);
        static readonly Color AccentGreen = new Color(0.28f, 0.86f, 0.54f, 1f);
        static readonly Color AccentAmber = new Color(0.96f, 0.62f, 0.20f, 1f);
        static readonly Color AccentRed = new Color(0.92f, 0.32f, 0.28f, 1f);
        static readonly Color EmergencyOrange = new Color(0.95f, 0.42f, 0.16f, 1f);

        GameObject canvasGo;
        GameObject chipGo;
        Image chipBg;
        Outline chipOutline;
        Image chipBadgeBg;
        TMP_Text chipBadgeText;
        TMP_Text chipText;

        GameObject panelOverlay;
        Transform listRoot;
        TMP_Text panelSubText;
        TMP_Text panelMsgText;
        Button formBtn;
        TMP_Text formBtnLabel;

        // Globe alert dispatch button (rides on the Globe toast / event banner)
        GameObject alertBtnGo;
        TMP_Text alertBtnLabel;
        string alertMissionId = "";
        string alertTeamId = "";

        MainGameColony lastColony;
        float nextRefresh;

        public static MainGameQrfUI Ensure()
        {
            if (instance != null) return instance;
            var go = new GameObject("MainGameQrfUI");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MainGameQrfUI>();
            instance.BuildUi();
            return instance;
        }

        public static void RefreshHud(MainGameColony colony)
        {
            if (colony == null) return;
            var ui = Ensure();
            ui.lastColony = colony;
            ui.RefreshChip(colony);
            if (IsPanelOpen && Time.unscaledTime >= ui.nextRefresh)
            {
                ui.nextRefresh = Time.unscaledTime + 0.5f;
                ui.RefreshPanel(colony);
            }
        }

        public static void OpenPanel(MainGameColony colony)
        {
            if (colony == null) return;
            var ui = Ensure();
            ui.lastColony = colony;
            ui.panelMsgText.text = "";
            ui.panelOverlay.SetActive(true);
            ui.panelOverlay.transform.SetAsLastSibling();
            ui.RefreshPanel(colony);
        }

        public static void ClosePanel()
        {
            if (instance != null && instance.panelOverlay != null) instance.panelOverlay.SetActive(false);
        }

        /// <summary>Opens the crew-select screen as the QRF team editor (new team when teamId is empty).</summary>
        public static void OpenTeamEditor(MainGameColony colony, string teamId)
        {
            if (colony == null) return;
            ClosePanel();
            MainGameCrewDeployUI.OpenForQrfTeam(colony, teamId, null, () =>
            {
                if (colony.QrfTeams.Count > 0) OpenPanel(colony);
            });
        }

        void Update()
        {
            if (chipOutline == null || chipGo == null || !chipGo.activeSelf || lastColony == null) return;
            HideGlobeCardsBehindPanel(IsPanelOpen);
            bool cue = !lastColony.QrfFirstTeamFormed && lastColony.TerraformChapterActive;
            if (cue)
            {
                float p = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f);
                chipOutline.effectColor = Color.Lerp(AccentGold, Color.white, p * 0.6f);
                chipBg.color = Color.Lerp(NavyBg, new Color(0.30f, 0.22f, 0.06f, 0.97f), p);
            }
        }

        readonly List<GameObject> hiddenBehindPanel = new();

        void HideGlobeCardsBehindPanel(bool open)
        {
            if (open)
            {
                foreach (var rt in FindObjectsByType<RectTransform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (rt == null || !rt.gameObject.activeSelf) continue;
                    string n = rt.gameObject.name;
                    if (n == "Geoscape Anomaly Card" || n == "GuideCallout" || n == "GuideSpotlightFrame")
                    {
                        rt.gameObject.SetActive(false);
                        if (!hiddenBehindPanel.Contains(rt.gameObject)) hiddenBehindPanel.Add(rt.gameObject);
                    }
                }
            }
            else if (hiddenBehindPanel.Count > 0)
            {
                foreach (var go in hiddenBehindPanel) if (go != null) go.SetActive(true);
                hiddenBehindPanel.Clear();
            }
        }

        void BuildUi()
        {
            canvasGo = new GameObject("QrfHudCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var c = canvasGo.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 6290; // above the Planet Map (1350) and its pin cards; below the Crew Select modal (6300)
            var cs = canvasGo.GetComponent<CanvasScaler>();
            cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            cs.referenceResolution = new Vector2(1920f, 1080f);
            cs.matchWidthOrHeight = 0.5f;

            // Compact QRF chip directly under the Readiness pill.
            chipGo = MakeRect("QrfChip", canvasGo.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-148f, -188f), new Vector2(268f, 40f));
            chipBg = chipGo.AddComponent<Image>();
            chipBg.color = NavyBg;
            chipOutline = chipGo.AddComponent<Outline>();
            chipOutline.effectColor = EmergencyOrange;
            chipOutline.effectDistance = new Vector2(1.5f, -1.5f);
            var btn = chipGo.AddComponent<Button>();
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(OnChipClicked);

            var badge = MakeRect("QrfBadge", chipGo.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(24f, 0f), new Vector2(34f, 28f));
            chipBadgeBg = badge.AddComponent<Image>();
            chipBadgeBg.color = EmergencyOrange;
            chipBadgeText = MakeText(badge.transform, "B", "QRF", 13f, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(34f, 28f), TextAlignmentOptions.Center);
            chipText = MakeText(chipGo.transform, "Detail", "", 13f, FontStyles.Bold, Color.white, new Vector2(62f, 0f), new Vector2(196f, 34f), TextAlignmentOptions.Left, leftPivot: true);

            // Status panel
            panelOverlay = MakeRect("QrfPanelOverlay", canvasGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            panelOverlay.AddComponent<Image>().color = new Color(0.02f, 0.04f, 0.08f, 0.72f);
            var card = MakeRect("QrfCard", panelOverlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980f, 620f));
            card.AddComponent<Image>().color = NavyBg;
            var cardFill = MakeRect("CardFill", card.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            cardFill.AddComponent<Image>().color = new Color(NavyBg.r, NavyBg.g, NavyBg.b, 1f);
            cardFill.GetComponent<Image>().raycastTarget = false;
            var co = card.AddComponent<Outline>();
            co.effectColor = EmergencyOrange;
            co.effectDistance = new Vector2(2f, -2f);

            var hdr = MakeRect("Hdr", card.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -32f), new Vector2(0f, 64f));
            hdr.AddComponent<Image>().color = new Color(0.07f, 0.14f, 0.25f, 1f);
            MakeText(hdr.transform, "Title", "QRF TEAMS  -  EMERGENCY RESPONSE", 20f, FontStyles.Bold, Color.white, new Vector2(24f, 0f), new Vector2(600f, 32f), TextAlignmentOptions.Left, leftPivot: true);
            MakeButton(hdr.transform, "CloseBtn", "CLOSE", new Vector2(426f, 0f), new Vector2(96f, 36f), new Color(0.24f, 0.28f, 0.36f, 1f), ClosePanel, out _, out _);

            panelSubText = MakeText(card.transform, "Sub", "", 14f, FontStyles.Bold, AccentCyan, new Vector2(24f, -84f), new Vector2(920f, 24f), TextAlignmentOptions.Left, leftPivot: true, top: true);

            var body = MakeRect("Body", card.transform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, -30f), new Vector2(-48f, -190f));
            var vlg = body.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 10f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            listRoot = body.transform;

            panelMsgText = MakeText(card.transform, "Msg", "", 13.5f, FontStyles.Bold, AccentAmber, new Vector2(24f, 36f), new Vector2(600f, 26f), TextAlignmentOptions.Left, leftPivot: true, bottom: true);
            formBtn = MakeButton(card.transform, "FormBtn", "FORM QRF TEAM", new Vector2(-150f, 38f), new Vector2(260f, 46f), new Color(0.14f, 0.56f, 0.36f, 1f), OnFormClicked, out _, out formBtnLabel);
            var frt = formBtn.GetComponent<RectTransform>();
            frt.anchorMin = frt.anchorMax = new Vector2(1f, 0f);
            frt.pivot = new Vector2(1f, 0.5f);
            frt.anchoredPosition = new Vector2(-24f, 38f);

            panelOverlay.SetActive(false);
        }

        void OnChipClicked()
        {
            if (lastColony == null) return;
            if (lastColony.QrfTeams.Count == 0 && lastColony.CanFormQrfTeam()) OpenTeamEditor(lastColony, "");
            else OpenPanel(lastColony);
        }

        void OnFormClicked()
        {
            if (lastColony == null) return;
            if (!lastColony.CanFormQrfTeam(out string why))
            {
                panelMsgText.text = MainGameUiText.SanitizeForTmp(why);
                return;
            }
            OpenTeamEditor(lastColony, "");
        }

        void RefreshChip(MainGameColony colony)
        {
            if (chipGo == null) return;
            bool show = colony.TerraformChapterActive && !colony.ContractCancelled
                && !MainGameCrewDeployUI.IsOpen && !IsPanelOpen;
            if (chipGo.activeSelf != show) chipGo.SetActive(show);
            if (!show) return;

            int teams = colony.QrfTeams.Count;
            if (teams == 0)
            {
                chipBadgeBg.color = AccentGold;
                chipBadgeText.color = new Color(0.05f, 0.08f, 0.14f, 1f);
                chipText.text = !colony.CanFormQrfTeam() ? "BUILD A QRF STATION" : (colony.QrfFirstTeamFormed ? "FORM QRF TEAM" : "FORM YOUR FIRST QRF");
                chipText.color = AccentGold;
                return;
            }
            chipBg.color = NavyBg;
            chipOutline.effectColor = EmergencyOrange;
            chipBadgeBg.color = EmergencyOrange;
            chipBadgeText.color = Color.white;
            chipText.color = Color.white;
            int ready = colony.CountReadyQrfTeams();
            string s = $"{teams} TEAM{(teams == 1 ? "" : "S")}  -  {ready} READY";
            // Show the most urgent non-ready status compactly.
            for (int i = 0; i < teams; i++)
            {
                var st = colony.GetQrfStatus(colony.QrfTeams[i]);
                if (st != QrfTeamStatus.Ready) { s = $"{colony.QrfTeams[i].name.Replace("QRF ", "")}: {MainGameColony.QrfStatusLabel(st)}"; break; }
            }
            chipText.text = MainGameUiText.SanitizeForTmp(s);
        }

        static Color StatusColor(QrfTeamStatus s) => s switch
        {
            QrfTeamStatus.Ready => AccentGreen,
            QrfTeamStatus.EnRoute => AccentGold,
            QrfTeamStatus.OnScene => EmergencyOrange,
            QrfTeamStatus.Returning => AccentCyan,
            QrfTeamStatus.CivilWork => new Color(0.28f, 0.72f, 0.96f, 1f),
            _ => AccentAmber
        };

        void RefreshPanel(MainGameColony colony)
        {
            if (colony == null || listRoot == null) return;
            panelSubText.text = MainGameUiText.SanitizeForTmp(
                $"Stations: {colony.QrfTeams.Count}/{colony.MaxQrfTeams()} teams (one team per QRF Station)   -   Teams on standby raise readiness at their station's camp and nearby camps");
            bool canForm = colony.CanFormQrfTeam();
            formBtn.interactable = canForm;
            formBtnLabel.text = canForm ? $"FORM {colony.NextQrfCallSign().ToUpperInvariant()}" : "ALL STATIONS FILLED";

            for (int i = listRoot.childCount - 1; i >= 0; i--) Destroy(listRoot.GetChild(i).gameObject);

            if (colony.QrfTeams.Count == 0)
            {
                var empty = new GameObject("Empty", typeof(RectTransform), typeof(LayoutElement));
                empty.transform.SetParent(listRoot, false);
                empty.GetComponent<LayoutElement>().preferredHeight = 60f;
                MakeText(empty.transform, "T", "No QRF team yet.", 16f, FontStyles.Bold, AccentGold, new Vector2(0f, 0f), new Vector2(800f, 40f), TextAlignmentOptions.Center);
                return;
            }

            for (int i = 0; i < colony.QrfTeams.Count; i++)
            {
                var team = colony.QrfTeams[i];
                if (team == null) continue;
                var v = colony.GetQrfTeamView(team);
                var row = new GameObject("Team_" + team.teamId, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                row.transform.SetParent(listRoot, false);
                row.GetComponent<LayoutElement>().preferredHeight = 118f;
                row.GetComponent<Image>().color = CardBg;

                var pill = MakeRect("Status", row.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(70f, -26f), new Vector2(116f, 30f));
                pill.AddComponent<Image>().color = StatusColor(v.Status);
                MakeText(pill.transform, "S", v.StatusLabel, 13f, FontStyles.Bold, new Color(0.05f, 0.08f, 0.14f, 1f), Vector2.zero, new Vector2(116f, 30f), TextAlignmentOptions.Center);

                MakeText(row.transform, "Name", MainGameUiText.SanitizeForTmp(team.name.ToUpperInvariant()), 19f, FontStyles.Bold, Color.white, new Vector2(140f, -26f), new Vector2(300f, 30f), TextAlignmentOptions.Left, leftPivot: true, top: true);
                string rank = $"{v.RankName} team  -  {team.teamXp} team XP" + (v.VeteranBonusPct > 0 ? $"  -  +{v.VeteranBonusPct}% odds" : "");
                MakeText(row.transform, "Rank", MainGameUiText.SanitizeForTmp(rank), 13f, FontStyles.Bold, AccentGold, new Vector2(440f, -26f), new Vector2(330f, 26f), TextAlignmentOptions.Left, leftPivot: true, top: true);

                string veh = team.VehicleKind == MainGameVehicle.Hopper && colony.HasHopper ? "Hopper" : "Pressurized Rover";
                var civJob = colony.FindActiveCivilJobForTeam(team);
                string civText = civJob != null ? $"   -   {civJob.label} ({Mathf.RoundToInt(civJob.Progress * 100f)}%)" : "";
                string assign = !string.IsNullOrEmpty(civText) ? civText : (string.IsNullOrEmpty(v.Assignment) ? "" : $"   -   {v.Assignment} ({MainGameAgeEventData.Short(v.EtaDays)})");
                MakeText(row.transform, "Station", MainGameUiText.SanitizeForTmp($"Station: {v.StationName}   -   {veh}   -   {MainGameColony.GearName(team.GearKind)}{assign}"),
                    13f, FontStyles.Normal, new Color(0.80f, 0.90f, 1f, 1f), new Vector2(16f, -58f), new Vector2(760f, 22f), TextAlignmentOptions.Left, leftPivot: true, top: true);
                MakeText(row.transform, "Crew", MainGameUiText.SanitizeForTmp(string.Join("    |    ", v.CrewLines)),
                    13f, FontStyles.Bold, Color.white, new Vector2(16f, -82f), new Vector2(940f, 22f), TextAlignmentOptions.Left, leftPivot: true, top: true);
                string ribbons = team.ribbons.Count > 0 ? "Ribbons: " + string.Join(", ", team.ribbons) : $"Calls answered: {team.missionsSucceeded}/{team.missionsRun}";
                MakeText(row.transform, "Ribbons", MainGameUiText.SanitizeForTmp(ribbons), 12.5f, FontStyles.Normal, AccentCyan, new Vector2(16f, -104f), new Vector2(640f, 20f), TextAlignmentOptions.Left, leftPivot: true, top: true);

                bool busy = v.Status == QrfTeamStatus.EnRoute || v.Status == QrfTeamStatus.OnScene || v.Status == QrfTeamStatus.Returning;
                string tid = team.teamId;
                if (!busy)
                {
                    var edit = MakeButton(row.transform, "Edit", "EDIT CREW", Vector2.zero, new Vector2(120f, 32f), new Color(0.14f, 0.40f, 0.60f, 1f),
                        () => OpenTeamEditor(colony, tid), out _, out _);
                    var ert = edit.GetComponent<RectTransform>();
                    ert.anchorMin = ert.anchorMax = new Vector2(1f, 1f); ert.pivot = new Vector2(1f, 1f);
                    ert.anchoredPosition = new Vector2(-146f, -10f);
                    var down = MakeButton(row.transform, "StandDown", "STAND DOWN", Vector2.zero, new Vector2(124f, 32f), new Color(0.30f, 0.22f, 0.24f, 1f),
                        () => { if (!colony.StandDownQrfTeam(tid, out string err)) panelMsgText.text = err; RefreshPanel(colony); RefreshChip(colony); }, out _, out _);
                    var drt = down.GetComponent<RectTransform>();
                    drt.anchorMin = drt.anchorMax = new Vector2(1f, 1f); drt.pivot = new Vector2(1f, 1f);
                    drt.anchoredPosition = new Vector2(-14f, -10f);
                    if (v.Status == QrfTeamStatus.CivilWork)
                    {
                        var rec = MakeButton(row.transform, "Recall", "RECALL", Vector2.zero, new Vector2(108f, 32f), EmergencyOrange,
                            () => { if (!colony.RecallQrfToStandby(tid, out string err)) panelMsgText.text = err; RefreshPanel(colony); RefreshChip(colony); }, out _, out _);
                        var rrt = rec.GetComponent<RectTransform>();
                        rrt.anchorMin = rrt.anchorMax = new Vector2(1f, 1f); rrt.pivot = new Vector2(1f, 1f);
                        rrt.anchoredPosition = new Vector2(-274f, -10f);
                    }
                    else if (!team.heavyExcavatorUpgraded && colony.IsFoundryCommissioned())
                    {
                        var exc = MakeButton(row.transform, "Excavator", "+EXCAVATOR", Vector2.zero, new Vector2(124f, 32f), AccentGold,
                            () => { if (!colony.TryOrderQrfHeavyExcavator(tid, out string err)) panelMsgText.text = err; RefreshPanel(colony); RefreshChip(colony); }, out _, out _);
                        var xrt = exc.GetComponent<RectTransform>();
                        xrt.anchorMin = xrt.anchorMax = new Vector2(1f, 1f); xrt.pivot = new Vector2(1f, 1f);
                        xrt.anchoredPosition = new Vector2(-274f, -10f);
                    }
                }
            }
        }

        // ── DISPATCH QRF on Globe alerts ──

        /// <summary>Shows a DISPATCH QRF button attached under the given alert element when a Ready team can answer a mission.</summary>
        public static void UpdateAlertDispatch(MainGameColony colony, GameObject alertElement, bool alertVisible, string missionId)
        {
            var ui = instance;
            if (colony == null || alertElement == null || !alertVisible || string.IsNullOrEmpty(missionId) || MainGameCrewDeployUI.IsOpen)
            {
                if (ui != null && ui.alertBtnGo != null && ui.alertBtnGo.activeSelf) ui.alertBtnGo.SetActive(false);
                return;
            }
            var mission = colony.FindGlobeAnomaly(missionId);
            if (mission == null || mission.completed || mission.expired || colony.FindActiveDeploymentForMission(missionId) != null)
            {
                if (ui != null && ui.alertBtnGo != null && ui.alertBtnGo.activeSelf) ui.alertBtnGo.SetActive(false);
                return;
            }
            var team = colony.FindNearestReadyQrf(mission, out float km);
            if (team == null)
            {
                if (ui != null && ui.alertBtnGo != null && ui.alertBtnGo.activeSelf) ui.alertBtnGo.SetActive(false);
                return;
            }
            ui = Ensure();
            if (ui.alertBtnGo == null || ui.alertBtnGo.transform.parent != alertElement.transform.parent)
            {
                if (ui.alertBtnGo != null) Destroy(ui.alertBtnGo);
                ui.alertBtnGo = new GameObject("Qrf Alert Dispatch", typeof(RectTransform), typeof(Image), typeof(Button));
                ui.alertBtnGo.transform.SetParent(alertElement.transform.parent, false);
                ui.alertBtnGo.GetComponent<Image>().color = EmergencyOrange;
                var ol = ui.alertBtnGo.AddComponent<Outline>();
                ol.effectColor = AccentGold;
                ol.effectDistance = new Vector2(2f, -2f);
                ui.alertBtnGo.GetComponent<Button>().onClick.AddListener(ui.OnAlertDispatch);
                var lgo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                lgo.transform.SetParent(ui.alertBtnGo.transform, false);
                var lrt = lgo.GetComponent<RectTransform>();
                lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = new Vector2(8f, 2f); lrt.offsetMax = new Vector2(-8f, -2f);
                ui.alertBtnLabel = lgo.GetComponent<TextMeshProUGUI>();
                ui.alertBtnLabel.fontSize = 17f;
                ui.alertBtnLabel.fontStyle = FontStyles.Bold;
                ui.alertBtnLabel.color = Color.white;
                ui.alertBtnLabel.alignment = TextAlignmentOptions.Center;
                ui.alertBtnLabel.raycastTarget = false;
                ui.alertBtnLabel.enableAutoSizing = true; ui.alertBtnLabel.fontSizeMin = 11f; ui.alertBtnLabel.fontSizeMax = 17f;
            }
            var art = alertElement.GetComponent<RectTransform>();
            var brt = ui.alertBtnGo.GetComponent<RectTransform>();
            brt.anchorMin = art.anchorMin; brt.anchorMax = art.anchorMax; brt.pivot = new Vector2(art.pivot.x, 1f);
            float alertBottom = art.anchoredPosition.y - art.rect.height * art.pivot.y * art.localScale.y;
            brt.anchoredPosition = new Vector2(art.anchoredPosition.x, alertBottom - 8f);
            brt.sizeDelta = new Vector2(Mathf.Max(320f, art.rect.width * art.localScale.x), 50f);
            brt.localScale = Vector3.one;

            var prev = colony.ComputeQrfOddsPreview(team, mission);
            ui.alertMissionId = mission.id;
            ui.alertTeamId = team.teamId;
            ui.alertBtnLabel.text = MainGameUiText.SanitizeForTmp($"DISPATCH {team.name.ToUpperInvariant()}  -  {Mathf.RoundToInt(km)} km  -  {MainGameAgeEventData.Short(prev.TravelDaysOneWay)}  -  {prev.TotalOddsPct}%");
            if (!ui.alertBtnGo.activeSelf) ui.alertBtnGo.SetActive(true);
            ui.alertBtnGo.transform.SetAsLastSibling();
        }

        void OnAlertDispatch()
        {
            if (lastColony == null) return;
            var map = MainGamePlanetMapUI.Instance;
            if (!lastColony.DispatchQrf(alertTeamId, alertMissionId, out string err))
            {
                if (alertBtnLabel != null) alertBtnLabel.text = MainGameUiText.SanitizeForTmp(err);
                return;
            }
            alertBtnGo.SetActive(false);
            string mid = alertMissionId;
            map?.QrfAfterDispatch(mid);
        }

        static GameObject MakeRect(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.anchoredPosition = pos; rt.sizeDelta = size;
            return go;
        }

        static TMP_Text MakeText(Transform parent, string name, string text, float size, FontStyles style, Color color,
            Vector2 pos, Vector2 sizeDelta, TextAlignmentOptions align, bool leftPivot = false, bool top = false, bool bottom = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(leftPivot ? 0f : 0.5f, top ? 1f : (bottom ? 0f : 0.5f));
            rt.pivot = new Vector2(leftPivot ? 0f : 0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        static Button MakeButton(Transform parent, string name, string label, Vector2 pos, Vector2 size, Color bg, Action onClick, out Image img, out TMP_Text txt)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            img = go.GetComponent<Image>();
            img.color = bg;
            var b = go.GetComponent<Button>();
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => onClick?.Invoke());
            var lgo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            lgo.transform.SetParent(go.transform, false);
            var lrt = lgo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = new Vector2(6f, 2f); lrt.offsetMax = new Vector2(-6f, -2f);
            txt = lgo.GetComponent<TextMeshProUGUI>();
            txt.text = label;
            txt.fontSize = 13.5f;
            txt.fontStyle = FontStyles.Bold;
            txt.color = Color.white;
            txt.alignment = TextAlignmentOptions.Center;
            txt.raycastTarget = false;
            return b;
        }
    }
}
