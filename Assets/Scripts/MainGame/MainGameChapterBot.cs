#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.UI;
using GameDevTV.RTS.UI.Containers;
using GameDevTV.RTS.UI.Components;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Playthrough bot for the terraform chapter (GB-46, Brian t703u). Editor-only harness: it never changes gameplay.
    /// Each <see cref="Tick"/> does ONE player-like action through the same paths the UI uses (hand cards, map buttons,
    /// upgrade-screen buttons, End Shift) and returns a status line. A line starting "SHOT:" asks the driver for a screenshot.
    /// No resources or points are injected.
    /// </summary>
    public static class MainGameChapterBot
    {
        static int lastWeek = -1;
        static int lastCountedWeek = -1;
        static readonly HashSet<string> tried = new();
        static int spendClicks;
        static int upgState; // 0 none, 1 shot taken before spending, 2 spending, 3 shot after
        static int excursion; // 0 not started, 1 out, 2 in view, 3 done
        static int foundWeekHighlands = -1;
        /// <summary>PK 26 travel: one shot of a trip blocked for want of a vehicle or fuel.</summary>
        static bool blockedTripShot;
        static int shotReportWeek = -1;
        static int lastMilestone = -1;
        static int lastRegularShot = -100;
        static int shotMapWeek = -100;
        static bool logHooked;
        // PK Card disasters: hazards seen so far, and the one-off shots (card risk, impending, repair).
        static readonly Dictionary<MainGameHazard, int> seenHazards = new();
        static readonly HashSet<MainGameImpendingHazard> seenImpending = new();
        static bool impendingShot, repairShot;
        static int cardRiskState;
        static bool raisedCardShot, strainPanelShot;
        public static readonly List<string> HazardLog = new();
        static readonly List<string> weekLog = new();
        public static readonly Dictionary<string, string> Errors = new();
        public static readonly Dictionary<string, string> Lint = new();
        public static readonly List<string> Events = new();
        public static int GhgTarget = 5;
        /// <summary>PK 25 (a): Regolith Processors the bot keeps at home (0 = old behaviour, for comparison runs).</summary>
        public static int RegolithTarget = 3;
        /// <summary>PK 25 (b): CO2 Collectors the bot builds.</summary>
        public static int Co2Target = 1;
        /// <summary>PK 26: Sabatier Plants and Small Nuclear Reactors the bot builds once researched.</summary>
        public static int SabatierTarget = 1;
        public static int ReactorTarget = 1;
        /// <summary>PK 26: order the bot researches the tree in (first one it can start wins).</summary>
        public static readonly MainGameResearchId[] ResearchOrder =
        {
            MainGameResearchId.ScienceLab, MainGameResearchId.RegolithProcessing, MainGameResearchId.FasterBuild,
            MainGameResearchId.SabatierFuel, MainGameResearchId.PressurizedRover, MainGameResearchId.SmallNuclearReactor,
            MainGameResearchId.Hopper, MainGameResearchId.SinteredRoads, MainGameResearchId.LongerPowerReach,
            MainGameResearchId.ExtraScanType, MainGameResearchId.ExtendedSurvey,
        };
        public static int Shifts;
        public static string Pending = "";

        static void Hook()
        {
            if (logHooked) return;
            logHooked = true;
            Application.logMessageReceived += (msg, stack, type) =>
            {
                var c = MainGameController.Instance?.Colony;
                string w = c != null ? $"w{c.Week}" : "w?";
                if (msg.StartsWith("[MainGame Week")) { weekLog.Add(msg); return; }
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                {
                    if (msg.Contains("EndWeek loop exceeded") || msg.Contains("Unsearched deposits")) return;
                    string key = msg.Length > 140 ? msg.Substring(0, 140) : msg;
                    if (!Errors.ContainsKey(key)) Errors[key] = w;
                }
            };
        }

        public static void Reset()
        {
            lastWeek = -1; lastCountedWeek = -1; tried.Clear(); spendClicks = 0; upgState = 0; excursion = 0; foundWeekHighlands = -1; blockedTripShot = false;
            shotReportWeek = -1; lastMilestone = -1; lastRegularShot = -100; shotMapWeek = -100; weekLog.Clear();
            Errors.Clear(); Lint.Clear(); Events.Clear(); Shifts = 0; Pending = "";
            seenHazards.Clear(); seenImpending.Clear(); impendingShot = false; repairShot = false; cardRiskState = 0; raisedCardShot = false; strainPanelShot = false; HazardLog.Clear();
        }

        public static string Report()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"weeks={Shifts}");
            foreach (var kv in Errors) sb.AppendLine($"ERR {kv.Value}: {kv.Key}");
            foreach (var kv in Lint) sb.AppendLine($"LINT {kv.Value}: {kv.Key}");
            foreach (var e in Events) sb.AppendLine("EVENT " + e);
            var hc = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (hc != null)
            {
                sb.Append("HAZARDS total=").Append(hc.HazardTotal);
                foreach (MainGameHazard h in Enum.GetValues(typeof(MainGameHazard)))
                    if (h != MainGameHazard.None && hc.HazardCount(h) > 0) sb.Append(' ').Append(h).Append('=').Append(hc.HazardCount(h));
                sb.AppendLine();
            }
            if (hc != null) sb.AppendLine($"PEAK risk {hc.PeakRiskChance * 100f:0.#}% ({hc.PeakRiskLabel})");
            foreach (var h in HazardLog) sb.AppendLine("HAZARD " + h);
            return sb.ToString();
        }

        /// <summary>Prologue UI playthrough: same upgrade flow as <see cref="TickInner"/> (screenshots + Done).</summary>
        public static string TickUpgradeJuncture(MainGameColony c, bool lintScene = true)
        {
            if (c == null || !c.HasPendingUpgradeJuncture) return null;
            Hook();
            MainGameHUD.Instance?.PresentUpgradeIfPending();
            var done = Find(s => s == "Done");
            if (done == null) return "wait:upgrade_waiting_for_done";
            if (upgState == 0) { upgState = 1; spendClicks = 0; if (lintScene) LintScene(c.Week); return $"SHOT:upgrade_before_w{c.Week}"; }
            const int maxSpendPerJuncture = 8;
            if (upgState <= 2 && spendClicks < maxSpendPerJuncture)
            {
                var b = Find(s => (s.StartsWith("Train to") || s.StartsWith("Raise ") || s.StartsWith("Upgrade  -")
                                   || s.StartsWith("Upgrade -") || s.StartsWith("Upgrade ·"))
                                  && !s.Contains("needs", StringComparison.OrdinalIgnoreCase)
                                  && !s.Contains("maxed", StringComparison.OrdinalIgnoreCase)
                                  && (s.Contains("pt") || s.Contains("pts")));
                if (b != null) { upgState = 2; spendClicks++; b.onClick.Invoke(); return $"act:upgrade_spend #{spendClicks}"; }
                upgState = 3; return $"SHOT:upgrade_after_w{c.Week}";
            }
            upgState = 0;
            Events.Add($"w{c.Week} upgrade screen done, {spendClicks} spends, pool {c.UpgradePoints}, crew pts {c.CrewUpgradePointsTotal()}");
            done.onClick.Invoke();
            return "act:upgrade_done";
        }

        static Button Find(Func<string, bool> pred, string goName = null)
        {
            foreach (var b in UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None))
            {
                if (!b.gameObject.activeInHierarchy || !b.interactable) continue;
                var t = b.GetComponentInChildren<TMP_Text>();
                if (t == null) continue;
                string s = t.text.Trim();
                if (goName != null && b.gameObject.name != goName) continue;
                if (pred(s)) return b;
            }
            return null;
        }

        public static string ButtonsDumpPublic() => ButtonsDump();

        static string ButtonsDump()
        {
            var sb = new StringBuilder();
            foreach (var b in UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None))
            {
                if (!b.gameObject.activeInHierarchy) continue;
                var t = b.GetComponentInChildren<TMP_Text>();
                if (t == null) continue;
                string s = t.text.Trim().Replace("\n", " ");
                if (s.Length > 30) s = s.Substring(0, 30);
                sb.Append('[').Append(s).Append(b.interactable ? "" : "~").Append(']');
            }
            return sb.ToString();
        }

        static void LintScene(int week)
        {
            foreach (var t in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None))
            {
                if (!t.gameObject.activeInHierarchy) continue;
                string s = t.text ?? "";
                if (s.Length == 0) continue;
                string bad = null;
                if (s.Contains("NaN") || s.Contains("Infinity")) bad = "NaN/Infinity";
                else if (s.Contains("{0}") || s.Contains("{1}")) bad = "unformatted {n}";
                else if (s.Contains("null") && !s.Contains("nullify")) bad = "null in text";
                else if (s.Contains("-0.0°") ) bad = "negative zero";
                else if (t.isTextOverflowing && t.overflowMode == TextOverflowModes.Truncate) bad = "truncated";
                else if (s.Contains("  ") == false && s.Contains("<color=") && !s.Contains("</color>")) bad = "unclosed color tag";
                if (bad == null) continue;
                string key = bad + ": " + (s.Length > 90 ? s.Substring(0, 90) : s).Replace("\n", " ");
                if (!Lint.ContainsKey(key)) Lint[key] = $"w{week} {t.gameObject.name}";
            }
        }

        static int Sector(MainGameSectorSpecialty sp, string name = null)
        {
            for (int i = 0; i < MainGamePlanetData.Sectors.Length; i++)
                if (MainGamePlanetData.Sectors[i].Specialty == sp && (name == null || MainGamePlanetData.Sectors[i].Name == name)) return i;
            return -1;
        }

        static int Building(MainGameColony c, MainGameBuildingId id)
        {
            // PK Card disasters: a broken building still counts; its crew repairs it, the bot does not build a spare.
            int n = c.CountBuiltIncludingBroken(id);
            foreach (var st in c.Board.Sites) if (st.Id == id) n++;
            return n;
        }

        static string Place(MainGameColony c, string card, MainGameBuildingId id, string why)
        {
            string key = "place:" + id;
            if (tried.Contains(key)) return null;
            if (c.GetStock(MainGameResourceId.Minerals) < MainGameData.MineralCost(id)) return null;
            tried.Add(key);
            if (!BottomBarActionsUI.EditorPlaytestSelectHandCard(card)) { Events.Add($"w{c.Week} no hand card '{card}'"); return "act:no_card_" + card; }
            if (PlayerInput.TryGetPlaytestPlacementTile(out int tile) && PlayerInput.Instance.EditorPlaytestPlaceAtTile(tile))
            {
                Events.Add($"w{c.Week} built {card} ({why})");
                return $"act:placed {card} tile={tile} ({why})";
            }
            PlayerInput.Instance?.PlaytestCancelPlacement();
            Events.Add($"w{c.Week} COULD NOT PLACE {card} ({why})");
            return "act:place_failed_" + card;
        }

        public static string Tick()
        {
            try { MainGamePlanetMapUI.EnsureLegacyForBot(); return TickInner(); }
            catch (Exception e) { return "ERR " + e.GetType().Name + ": " + e.Message + " @ " + (e.StackTrace ?? "").Split('\n')[0]; }
        }

        static string TickInner()
        {
            Hook();
            var ctrl = MainGameController.Instance;
            var c = ctrl?.Colony;
            if (!Application.isPlaying || ctrl == null || c == null) return "wait:boot";
            var hud = MainGameHUD.Instance;
            if (c.Week != lastWeek) { lastWeek = c.Week; tried.Clear(); }

            if (c.ContractCancelled) return "STOP:cancelled " + c.ContractMessage;
            if (c.LivingPlanetWon && c.LivingPlanetCelebrated)
            {
                if (shotMapWeek != -999) { shotMapWeek = -999; return "SHOT:win_screen"; }
                return "WON";
            }

            string upg = TickUpgradeJuncture(c);
            if (upg != null) return upg;
            upgState = 0;

            // 2) Modal buttons a player would press.
            var keep = c.TerraformChapterActive ? null : Find(s => s == "Keep Playing");
            if (keep != null)
            {
                if (shotReportWeek != -777) { shotReportWeek = -777; return "SHOT:contract_keep_playing"; }
                shotReportWeek = -1; keep.onClick.Invoke(); Events.Add($"w{c.Week} keep playing -> terraform chapter"); return "act:keep_playing";
            }
            var cont = Find(s => s == "Continue");
            if (cont != null) { cont.onClick.Invoke(); return "act:continue"; }
            // Play like a person: Next shift lets the clock run (days off, builds and rest happen on clock days).
            // Pressing only Pause + End Shift leaves the Deep-Core build and crew mood stuck (see PK proposed item, GB-46).
            var pause = Find(s => s == "Next week") ?? Find(s => s == "Next shift");
            if (pause != null)
            {
                if (shotReportWeek != c.Week)
                {
                    shotReportWeek = c.Week; LintScene(c.Week);
                    string tag = "report";
                    foreach (var l in weekLog)
                    {
                        string ll = l.ToLowerInvariant();
                        if (ll.Contains("retire")) { tag = "report_retire"; Events.Add($"w{c.Week} {l}"); }
                        else if (ll.Contains("year") && ll.Contains("skip")) tag += "_skip";
                        else if (ll.Contains("colony ship")) tag += "_ship";
                        else if (ll.Contains("born") || ll.Contains("child")) tag += "_birth";
                    }
                    weekLog.Clear();
                    return $"SHOT:{tag}_w{c.Week}";
                }
                pause.onClick.Invoke();
                return "act:report_next_shift";
            }
            var closeMap = Find(s => s == "Close map");
            if (closeMap != null)
            {
                closeMap.onClick.Invoke(); return "act:close_map";
            }
            if (hud != null && hud.BriefingBlocksClicks)
                return "wait:blocked buttons=" + ButtonsDump();

            if (!c.TerraformChapterActive) return "noop:not_in_chapter";

            // PK Card disasters: log every hazard; shoot the card risk, the first impending announcement, the first of each
            // hazard kind, and the first repair in progress. Repairs themselves are the colonists' job (Engineer or Builder).
            string hz = HazardStep(c, hud);
            if (hz != null) return hz;

            // 3) Goal and regular shots.
            if (c.TerraformMilestone != lastMilestone)
            {
                int m = c.TerraformMilestone;
                bool first = lastMilestone < 0;
                lastMilestone = m;
                if (!first) { Events.Add($"w{c.Week} goal {m}/{MainGameWorksData.Goals.Length}: {c.TerraformMetersLine()}"); return $"SHOT:goal{m}_w{c.Week}"; }
            }
            if (c.Week - lastRegularShot >= 12) { lastRegularShot = c.Week; return $"SHOT:regular_w{c.Week}"; }

            // 4) Camps: excursion to the first outpost and back (camp moves).
            if (c.ActiveCampIndex != 0)
            {
                if (excursion == 1) { excursion = 2; return $"SHOT:outpost_view_w{c.Week}"; }
                string why;
                bool ok = ctrl.SwitchToCamp(0, out why);
                excursion = 3; Events.Add($"w{c.Week} camp back home ok={ok} {why}");
                return "act:camp_home " + ok + " " + why;
            }
            int highlands = Sector(MainGameSectorSpecialty.MineralHighlands);
            int polar = Sector(MainGameSectorSpecialty.PolarIce, "North Polar Cap");
            if (excursion == 0 && highlands >= 0 && c.PlanetSectors[highlands].Founded && c.Week >= foundWeekHighlands + 3 && foundWeekHighlands >= 0)
            {
                string why;
                bool ok = ctrl.SwitchToCamp(highlands, out why);
                excursion = ok ? 1 : 3;
                Events.Add($"w{c.Week} camp visit Highlands ok={ok} {why}");
                return "act:camp_visit " + ok + " " + why;
            }
            if (excursion == 2 || excursion == 1) excursion = 3;
            if (excursion == 3 && shotMapWeek < 0 && shotMapWeek != -999) { }
            if (c.Week - shotMapWeek >= 25 && Find(s => s == "Close map") == null)
            {
                shotMapWeek = c.Week;
                MainGamePlanetMapUI.Open();
                return $"SHOT:planet_map_w{c.Week}";
            }

            // 5) One decision per tick (port of the unassisted test player), then let the clock run at the fastest speed.
            string act = Decide(c, highlands, polar);
            if (act != null) return act;

            var clock = MainGameTimeLapse.Instance;
            if (clock != null && clock.CurrentSpeed != MainGameTimeLapse.Speed.Faster)
            {
                clock.SetSpeed(MainGameTimeLapse.Speed.Faster);
                return "act:clock_4x";
            }
            if (c.Week != lastCountedWeek) { lastCountedWeek = c.Week; Shifts++; }
            return $"wait:clock_running week {c.Week}";
        }

        static string HazardStep(MainGameColony c, MainGameHUD hud)
        {
            // Hand cards show their risk on the card face (MainGame hand cards have no hover tooltip).
            if (cardRiskState == 0 && Shifts >= 2)
            {
                var faces = new List<string>();
                foreach (var b in UnityEngine.Object.FindObjectsByType<UIActionButton>(FindObjectsSortMode.None))
                {
                    if (!b.gameObject.activeInHierarchy) continue;
                    foreach (var tx in b.GetComponentsInChildren<TMP_Text>())
                        if (tx.text.Contains("risk ")) faces.Add(tx.text.Replace("\n", " "));
                }
                if (faces.Count >= 2)
                {
                    cardRiskState = 1;
                    Events.Add($"w{c.Week} card faces show risk: {string.Join(" | ", faces)}");
                    return $"SHOT:card_risk_w{c.Week}";
                }
            }
            if (!raisedCardShot && cardRiskState == 1)
            {
                var up = new List<string>();
                foreach (var b in UnityEngine.Object.FindObjectsByType<UIActionButton>(FindObjectsSortMode.None))
                {
                    if (!b.gameObject.activeInHierarchy) continue;
                    foreach (var tx in b.GetComponentsInChildren<TMP_Text>())
                        if (tx.text.Contains("risk ") && tx.text.Contains("↑")) up.Add(tx.text.Replace("\n", " "));
                }
                if (up.Count > 0)
                {
                    raisedCardShot = true;
                    Events.Add($"w{c.Week} raised card faces: {string.Join(" | ", up)}");
                    return $"SHOT:card_raised_w{c.Week}";
                }
            }
            if (!strainPanelShot)
            {
                var lines = c.RaisedRiskLines();
                if (lines.Count >= 1 && c.StatsText().Contains("Raised risk"))
                {
                    strainPanelShot = true;
                    Events.Add($"w{c.Week} HAZARDS panel strain: {string.Join(" ", lines)}");
                    return $"SHOT:hazards_panel_strain_w{c.Week}";
                }
            }
            foreach (MainGameHazard hk in Enum.GetValues(typeof(MainGameHazard)))
            {
                if (hk == MainGameHazard.None) continue;
                int n = c.HazardCount(hk);
                seenHazards.TryGetValue(hk, out int was);
                if (n <= was) continue;
                seenHazards[hk] = n;
                HazardLog.Add($"w{c.Week} {hk} #{n}: {c.LastHazardNote}");
                Events.Add($"w{c.Week} HAZARD {hk}: {c.LastHazardNote}");
                if (was == 0)
                {
                    hud?.ShowNote(new List<string> { c.LastHazardNote });
                    return $"SHOT:hazard_{hk}_w{c.Week}";
                }
            }
            MainGameImpendingHazard fresh = null;
            foreach (var x in c.ImpendingHazards) if (!seenImpending.Contains(x)) { fresh = x; break; }
            if (fresh != null)
            {
                var ih = fresh;
                seenImpending.Add(ih);
                HazardLog.Add($"w{c.Week} IMPENDING {ih.Kind} in {ih.ShiftsLeft} ({ih.Source})");
                Events.Add($"w{c.Week} IMPENDING {ih.Kind} in {ih.ShiftsLeft} weeks from {ih.Source}");
                if (!impendingShot)
                {
                    impendingShot = true;
                    hud?.ShowNote(new List<string> { $"Impending {MainGameHazardData.HazardName(ih.Kind)} in {ih.ShiftsLeft} weeks: the price of the {ih.Source}." });
                    return $"SHOT:impending_{ih.Kind}_w{c.Week}";
                }
            }
            if (!repairShot)
            {
                foreach (var t in c.Board.Tiles)
                {
                    if (!t.Broken) continue;
                    var crew = c.CrewAt(t.Index, ColonistState.Building);
                    if (crew.Count == 0) continue;
                    repairShot = true;
                    string line = $"{crew[0].Name} is repairing the {MainGameData.Get(t.Building).DisplayName} after the {MainGameHazardData.HazardName((MainGameHazard)t.BrokenBy)}: {t.RepairLeft} week{(t.RepairLeft == 1 ? "" : "s")} left.";
                    Events.Add($"w{c.Week} REPAIR {line}");
                    hud?.ShowNote(new List<string> { line });
                    return $"SHOT:repair_w{c.Week}";
                }
            }
            return null;
        }

        static string Decide(MainGameColony c, int highlands, int polar)
        {
            int people = c.Roster.Count;
            int mats() => c.GetStock(MainGameResourceId.Minerals);
            int outpostEat = 0;
            foreach (var s in c.PlanetSectors) if (s.Founded && !s.IsHome) outpostEat += s.Crew.Count * 7;
            int foodWant = (people + 3) * 7 + outpostEat;
            string r;
            if (Building(c, MainGameBuildingId.Greenhouse) * MainGameData.GreenhouseRationsPerWeek * 9 / 10 < foodWant
                && (r = Place(c, "Greenhouse", MainGameBuildingId.Greenhouse, $"food, people {people}")) != null) return r;
            int procs = Building(c, MainGameBuildingId.Oxygen);
            if (procs * 12 < (people + 3) * MainGameData.O2PerColonist + 2 && mats() >= 14 + 18)
            {
                if ((r = Place(c, "Atmosphere", MainGameBuildingId.Oxygen, "air")) != null) return r;
            }
            if (Building(c, MainGameBuildingId.Oxygen) > Building(c, MainGameBuildingId.WindTurbine) && (r = Place(c, "Windmill", MainGameBuildingId.WindTurbine, "power for processor")) != null) return r;
            int iceNeed = Building(c, MainGameBuildingId.Oxygen) * 4 + Math.Max(0, people - 12 - people * 7 / 20) / 2 + 1;
            int iceLeft = 0;
            foreach (var t in c.Board.Tiles) if (t.Feature == MainGameFeature.Ice) iceLeft += t.DepositLeft;
            if (Building(c, MainGameBuildingId.Aquifer) * 8 < iceNeed && iceLeft > 0 && (r = Place(c, "Aquifer", MainGameBuildingId.Aquifer, $"ice, left {iceLeft}")) != null) return r;
            bool wasteShort = c.WasteCapacityPerDay < people + 2;
            if ((c.FreeBeds < 3 && c.PopulationTotal < MainGameWorksData.WinPopulation + 3 || wasteShort)
                && (r = Place(c, "Habitat", MainGameBuildingId.Habitat, $"beds {c.TotalBeds()} people {people}")) != null) return r;
            if (Building(c, MainGameBuildingId.Commons) * MainGameData.CommonsRestSeats < people - 6 && c.Satisfaction < 70
                && (r = Place(c, "Commons", MainGameBuildingId.Commons, "mood")) != null) return r;
            // PK 26: keep a project running, cheapest-useful first.
            if (c.Research != null && c.Research.Active == MainGameResearchId.None)
                foreach (var rid in ResearchOrder)
                    if (c.Research.WhyCannotBegin(rid) == null && c.Research.TryBegin(rid, out _))
                    {
                        CardDeckController.Instance?.ConsumeResearchCardFromHand();
                        Events.Add($"w{c.Week} research {rid}");
                        return "act:research " + rid;
                    }
            // PK 26: one Science Lab as soon as it is researched.
            if (Building(c, MainGameBuildingId.ScienceLab) < 1 && c.Unlocked.Contains(MainGameBuildingId.ScienceLab)
                && mats() >= MainGameData.ScienceLabMineralCost + 6
                && (r = Place(c, "Science Lab", MainGameBuildingId.ScienceLab, $"research, materials {mats()}")) != null) return r;
            // PK 25 (a): a person short on Materials builds Regolith Processors (steady income once the Deep-Core runs dry).
            int regs = Building(c, MainGameBuildingId.RegolithProcessor);
            if (regs < RegolithTarget && c.Unlocked.Contains(MainGameBuildingId.RegolithProcessor)
                && mats() >= MainGameData.RegolithProcessorMineralCost + 6
                && (r = Place(c, "Regolith Processor", MainGameBuildingId.RegolithProcessor, $"materials {mats()}, processors {regs}")) != null) return r;
            // PK 26: a Sabatier Plant once Materials income is running; collectors only after it exists (Brian t14u).
            int sabs = Building(c, MainGameBuildingId.SabatierPlant);
            if (sabs < SabatierTarget && regs >= Math.Min(2, RegolithTarget) && c.Unlocked.Contains(MainGameBuildingId.SabatierPlant)
                && mats() >= MainGameData.SabatierMineralCost + 10
                && (r = Place(c, "Sabatier", MainGameBuildingId.SabatierPlant, $"fuel, materials {mats()}")) != null) return r;
            int co2s = Building(c, MainGameBuildingId.Co2Collector);
            if (co2s < Co2Target && c.CountFinished(MainGameBuildingId.SabatierPlant) > 0 && c.Unlocked.Contains(MainGameBuildingId.Co2Collector)
                && mats() >= MainGameData.Co2CollectorMineralCost + 10
                && (r = Place(c, "CO2 Collector", MainGameBuildingId.Co2Collector, $"materials {mats()}, collectors {co2s}")) != null) return r;
            // PK 26: one Small Nuclear Reactor for storm-proof power once researched.
            if (Building(c, MainGameBuildingId.SmallReactor) < ReactorTarget && c.Unlocked.Contains(MainGameBuildingId.SmallReactor)
                && mats() >= MainGameData.SmallReactorMineralCost + 10
                && (r = Place(c, "Nuclear Reactor", MainGameBuildingId.SmallReactor, $"storm power, materials {mats()}")) != null) return r;

            // PK 26 Mobility: build the researched vehicle (iron + Materials) before the trips that need it.
            var veh = c.NextVehicleToBuild();
            if (veh != MainGameVehicle.None && c.WhyCannotBuildVehicle(veh).Length == 0 && !tried.Contains("veh"))
            {
                tried.Add("veh");
                bool ok = c.TryBuildVehicle(veh, new List<string>());
                Events.Add($"w{c.Week} built vehicle {veh} ok={ok} ({c.LastPlanetNote})");
                if (ok)
                {
                    MainGamePlanetMapUI.OpenAt(veh == MainGameVehicle.Hopper ? polar : highlands, c.LastPlanetNote);
                    return $"SHOT:vehicle_built_{veh}_w{c.Week}";
                }
                return "act:built_vehicle " + veh + " " + ok;
            }
            if (highlands >= 0 && !c.PlanetSectors[highlands].Founded && c.PlanetSectors[highlands].TravelShiftsLeft == 0 && !blockedTripShot)
            {
                string whyTrip = c.WhyCannotFoundCamp(highlands);
                if (whyTrip.Contains("fuel") || whyTrip.Contains("rover"))
                {
                    blockedTripShot = true;
                    Events.Add($"w{c.Week} Highlands trip blocked: {whyTrip}");
                    MainGamePlanetMapUI.OpenAt(highlands);
                    return $"SHOT:trip_blocked_w{c.Week}";
                }
            }
            if (highlands >= 0 && !c.PlanetSectors[highlands].Founded && c.WhyCannotFoundCamp(highlands).Length == 0 && !tried.Contains("found"))
            {
                tried.Add("found");
                int ch4 = c.GetStock(MainGameResourceId.Methane), o2 = c.GetStock(MainGameResourceId.Oxidizer);
                bool ok = c.TryFoundCamp(highlands, new List<string>());
                if (ok) foundWeekHighlands = c.Week;
                Events.Add($"w{c.Week} found Highlands ok={ok} fuel {ch4}/{o2} -> {c.GetStock(MainGameResourceId.Methane)}/{c.GetStock(MainGameResourceId.Oxidizer)}");
                if (ok) { MainGamePlanetMapUI.OpenAt(highlands, c.LastPlanetNote); return $"SHOT:trip_highlands_w{c.Week}"; }
                return "act:found_highlands " + ok;
            }
            if (highlands >= 0 && polar >= 0 && c.PlanetSectors[highlands].Founded && !c.PlanetSectors[polar].Founded
                && c.Built(MainGamePlanetProject.NanorodLoft) + c.Queued(MainGamePlanetProject.NanorodLoft) > 0
                && c.WhyCannotFoundCamp(polar).Length == 0 && !tried.Contains("foundpolar"))
            {
                tried.Add("foundpolar");
                int ch4 = c.GetStock(MainGameResourceId.Methane), o2 = c.GetStock(MainGameResourceId.Oxidizer);
                bool ok = c.TryFoundCamp(polar, new List<string>());
                Events.Add($"w{c.Week} found polar ok={ok} fuel {ch4}/{o2} -> {c.GetStock(MainGameResourceId.Methane)}/{c.GetStock(MainGameResourceId.Oxidizer)}");
                if (ok) { MainGamePlanetMapUI.OpenAt(polar, c.LastPlanetNote); return $"SHOT:trip_polar_w{c.Week}"; }
                return "act:found_polar " + ok;
            }
            foreach (var s in c.PlanetSectors)
                if (s.Founded && !s.IsHome && s.Crew.Count > 0 && s.Rations < s.Crew.Count * 7 * 2 && c.AvailableRations > foodWant && !tried.Contains("sup" + s.Index))
                {
                    tried.Add("sup" + s.Index);
                    bool ok = c.TrySendSupplies(s.Index, new List<string>());
                    return "act:send_supplies " + s.Index + " " + ok;
                }

            if (mats() < 14) return null;
            bool Want(MainGamePlanetProject p)
            {
                int have = c.Built(p) + c.Queued(p);
                return p switch
                {
                    MainGamePlanetProject.GreenhouseFactory => have < (c.Built(MainGamePlanetProject.NanorodLoft) > 0 ? GhgTarget : 1),
                    MainGamePlanetProject.PolarRelease => have < 2,
                    MainGamePlanetProject.NanorodLoft => have < 1,
                    MainGamePlanetProject.SeedMicrobes or MainGamePlanetProject.SeedLichen or MainGamePlanetProject.SeedPlants => have < 1,
                    MainGamePlanetProject.CometImport => c.PlanetAtmosphere < 1.08f,
                    MainGamePlanetProject.MagneticShield => have < 1,
                    MainGamePlanetProject.OrbitalMirror => have < 2 && c.Built(MainGamePlanetProject.MagneticShield) > 0,
                    _ => false
                };
            }
            var order = new[]
            {
                MainGamePlanetProject.GreenhouseFactory, MainGamePlanetProject.NanorodLoft, MainGamePlanetProject.PolarRelease,
                MainGamePlanetProject.SeedMicrobes, MainGamePlanetProject.SeedLichen, MainGamePlanetProject.SeedPlants,
                MainGamePlanetProject.CometImport, MainGamePlanetProject.MagneticShield, MainGamePlanetProject.OrbitalMirror
            };
            foreach (var pr in order)
            {
                if (!Want(pr) || tried.Contains("proj" + pr)) continue;
                if (mats() - MainGameWorksData.Def(pr).Cost < 0) return null;
                string why = c.WhyCannotStartProject(pr);
                if (why.Length == 0)
                {
                    tried.Add("proj" + pr);
                    bool ok = c.TryStartProject(pr, new List<string>());
                    Events.Add($"w{c.Week} started {MainGameWorksData.Def(pr).Name} ok={ok}");
                    return "act:project " + pr + " " + ok;
                }
                if (why.Contains("Materials")) return null;
            }
            return null;
        }
    }
}
#endif
