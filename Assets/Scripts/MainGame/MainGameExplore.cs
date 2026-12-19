using System;
using System.Collections.Generic;
using GameDevTV.RTS.Environment;
using GameDevTV.RTS.Player;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>M74–M77 Light Explore: dry-camp aquifer policy helpers, rover recon, survey anomaly cards.</summary>
    public static class MainGameExplore
    {
        public static bool CampAllowsIceAquifer(MainGameColony colony)
        {
            if (colony == null) return MainGameCampFlavor.AllowsIce;
            return MainGameCampFlavor.HasNearSurfaceIce(colony.ActiveCamp.Def.Specialty);
        }
    }

    public sealed partial class MainGameColony
    {
        int reconShiftsLeft;
        bool reconWillSummary;
        readonly HashSet<int> surveyAnomalyDone = new();
        MainGameExploreDilemma pendingExploreDilemma;

        public bool RoverReconActive => reconShiftsLeft > 0;
        public int RoverReconShiftsLeft => reconShiftsLeft;
        public bool HasPendingExploreDilemma => pendingExploreDilemma != null;
        public MainGameExploreDilemma PeekExploreDilemma() => pendingExploreDilemma;

        public string WhyCannotStartRoverRecon()
        {
            if (ContractCancelled) return "Contract is cancelled.";
            if (!TerraformChapterActive) return "Finish the prologue contract first.";
            if (reconShiftsLeft > 0) return $"Rover recon in progress — {reconShiftsLeft} shift{(reconShiftsLeft == 1 ? "" : "s")} left.";
            if (!HasRover) return "No pressurized rover — build one from the Planet Map after you research Pressurized Rover.";
            if (RoverRepairShifts > 0) return $"The rover is under repair ({WeeksLeftSpan(RoverRepairShifts)}).";
            int ch4 = MainGameExploreData.ReconMethane, o2 = MainGameExploreData.ReconOxygen;
            if (HasRoads) { ch4 = (ch4 + 1) / 2; o2 = (o2 + 1) / 2; }
            int haveCh4 = GetStock(MainGameResourceId.Methane), haveO2 = GetStock(MainGameResourceId.Oxidizer);
            if (haveCh4 < ch4 || haveO2 < o2)
                return $"Not enough fuel for rover recon (needs {ch4} methane + {o2} oxygen; you have {haveCh4} + {haveO2}).";
            return "";
        }

        public bool TryStartRoverRecon(List<string> log = null)
        {
            string why = WhyCannotStartRoverRecon();
            if (why.Length > 0)
            {
                LastPlanetNote = why;
                log?.Add(why);
                return false;
            }

            int ch4 = MainGameExploreData.ReconMethane, o2 = MainGameExploreData.ReconOxygen;
            if (HasRoads) { ch4 = (ch4 + 1) / 2; o2 = (o2 + 1) / 2; }
            TrySpendStock(MainGameResourceId.Methane, ch4);
            TrySpendStock(MainGameResourceId.Oxidizer, o2);
            FuelMethaneBurned += ch4;
            FuelOxygenBurned += o2;
            reconShiftsLeft = MainGameExploreData.ReconShifts;
            reconWillSummary = (Week + ActiveCampIndex) % 2 == 0;
            LastPlanetNote =
                $"Rover recon launched ({ch4} methane + {o2} oxygen). Back in {reconShiftsLeft} shift{(reconShiftsLeft == 1 ? "" : "s")} — unpause time so the shift can end.";
            log?.Add(LastPlanetNote);
            return true;
        }

        void TickRoverRecon(List<string> log)
        {
            if (reconShiftsLeft <= 0) return;
            reconShiftsLeft--;
            if (reconShiftsLeft > 0) return;
            string result = reconWillSummary ? CompleteReconSectorSummary() : CompleteReconRevealPad();
            LastPlanetNote = result;
            log?.Add(result);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.ShowNote(new List<string> { result });
        }

        string CompleteReconSectorSummary()
        {
            var def = ActiveCamp.Def;
            int minerals = 0, iron = 0, regolith = 0, mystery = 0;
            var ctrl = MainGameController.Instance;
            var sm = SectorManager.Instance;
            if (sm?.Sectors != null)
            {
                foreach (var sector in sm.Sectors)
                {
                    if (sector?.Nodes == null) continue;
                    foreach (var node in sector.Nodes)
                    {
                        if (node == null || node.type == SectorNode.NodeType.Nexus) continue;
                        if (ctrl != null && MainGameResourceFog.IsActiveMysteryTarget(ctrl, node))
                        {
                            mystery++;
                            continue;
                        }
                        if (node.isExplored)
                        {
                            bool loot = node.visualGO != null
                                && node.visualGO.TryGetComponent(out HiddenResource hr)
                                && hr.IsDiscovered;
                            if (!loot) continue;
                        }
                        else
                            continue;

                        switch (node.type)
                        {
                            case SectorNode.NodeType.Minerals: minerals++; break;
                            case SectorNode.NodeType.Iron: iron++; break;
                            case SectorNode.NodeType.Regolith: regolith++; break;
                        }
                    }
                }
            }
            return $"Rover recon done at {def.Name} ({MainGamePlanetData.SpecialtyName(def.Specialty)}): "
                + $"{minerals} minerals, {iron} iron, {regolith} regolith pads mapped; {mystery} sites still show ?.";
        }

        string CompleteReconRevealPad()
        {
            var ctrl = MainGameController.Instance;
            if (ctrl == null) return "Rover recon finished but the map was not ready.";
            int home = HomeTileIndex();
            if (home < 0 || !ctrl.TryGetCell(home, out Vector2Int homeCell))
                return "Rover recon finished — no Command Post to range from.";

            SectorNode bestNode = null;
            int bestD = int.MaxValue;
            var sm = SectorManager.Instance;
            if (sm?.Sectors != null)
            {
                foreach (var sector in sm.Sectors)
                {
                    if (sector?.Nodes == null) continue;
                    foreach (var node in sector.Nodes)
                    {
                        if (node == null || node.isExplored || node.type == SectorNode.NodeType.Nexus) continue;
                        Vector2Int cell = ColonyTileGrid.WorldToCell(node.position);
                        int d = ColonyTileGrid.HexDistance(homeCell, cell);
                        if (d > MainGameExploreData.ReconPadHexRadius || d >= bestD) continue;
                        bestD = d;
                        bestNode = node;
                    }
                }
            }

            if (bestNode != null)
            {
                MainGameResourceFog.RevealNearWorld(bestNode.position);
                string type = bestNode.type.ToString();
                return $"Rover recon found a {type} deposit {bestD} hex{(bestD == 1 ? "" : "es")} from camp — marked on your map.";
            }

            foreach (var hr in UnityEngine.Object.FindObjectsByType<HiddenResource>(FindObjectsInactive.Include))
            {
                if (hr == null || hr.IsDiscovered) continue;
                Vector2Int cell = ColonyTileGrid.WorldToCell(hr.transform.position);
                int d = ColonyTileGrid.HexDistance(homeCell, cell);
                if (d > MainGameExploreData.ReconPadHexRadius) continue;
                MainGameResourceFog.RevealNearWorld(hr.transform.position);
                return $"Rover recon pinged a hidden {hr.ResourceTypeName} pad {d} hex{(d == 1 ? "" : "es")} out.";
            }

            return "Rover recon finished — nothing new in range. Try surveying on foot toward the yellow ? marks.";
        }

        /// <summary>After a Survey Team search finishes (M77). Call before deposit ? dismissals so cluster marks still exist.</summary>
        public void OnSurveySearchFinished(IList<int> path)
        {
            if (path == null || path.Count == 0 || ContractCancelled) return;
            var ctrl = MainGameController.Instance;
            if (ctrl == null) return;
            if (!TryClusterKeyFromSurveyPath(ctrl, path, out int key)) return;
            if (surveyAnomalyDone.Contains(key)) return;
            pendingExploreDilemma = BuildAnomalyDilemma(key);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.PresentExploreDilemma(pendingExploreDilemma);
        }

        static bool TryClusterKeyFromSurveyPath(MainGameController ctrl, IList<int> path, out int key)
        {
            key = 0;
            if (ctrl == null || path == null || path.Count == 0) return false;
            var pathCells = new HashSet<Vector2Int>();
            for (int i = 0; i < path.Count; i++)
                if (ctrl.TryGetCell(path[i], out Vector2Int c)) pathCells.Add(c);
            if (pathCells.Count == 0) return false;

            int bestD = int.MaxValue;
            Vector2Int bestCell = default;
            bool found = false;

            var sm = SectorManager.Instance;
            if (sm?.Sectors != null)
            {
                foreach (var sector in sm.Sectors)
                {
                    if (sector?.Nodes == null) continue;
                    foreach (var node in sector.Nodes)
                    {
                        if (node == null || node.isExplored || node.type == SectorNode.NodeType.Nexus) continue;
                        if (!MainGameSectorDepositBootstrap.IsMysteryNode(node)) continue;
                        Vector2Int nodeCell = ColonyTileGrid.WorldToCell(node.position);
                        int d = MinHexDistance(pathCells, nodeCell);
                        if (d > MainGameResourceFog.SurveyRevealHexRadius || d >= bestD) continue;
                        bestD = d;
                        bestCell = nodeCell;
                        found = true;
                    }
                }
            }

            foreach (var mark in MainGameInteractableIndex.DepositMarks)
            {
                if (mark == null) continue;
                if (!MainGameResourceFog.TrySurveyTileForGround(ctrl, mark.GroundPoint, out int tile)) continue;
                if (!ctrl.TryGetCell(tile, out Vector2Int markCell)) continue;
                int d = MinHexDistance(pathCells, markCell);
                if (d > MainGameResourceFog.SurveyRevealHexRadius || d >= bestD) continue;
                bestD = d;
                bestCell = markCell;
                found = true;
            }

            if (!found) return false;
            key = MainGameExploreData.PackClusterKey(bestCell);
            return true;
        }

        static int MinHexDistance(HashSet<Vector2Int> pathCells, Vector2Int target)
        {
            int best = int.MaxValue;
            foreach (var pc in pathCells)
            {
                int d = ColonyTileGrid.HexDistance(pc, target);
                if (d < best) best = d;
            }
            return best;
        }

        MainGameExploreDilemma BuildAnomalyDilemma(int clusterKey)
        {
            var kind = (MainGameExploreAnomalyKind)(1 + Math.Abs(clusterKey + Week) % 3);
            PickAnomalyColonist(out string speaker, out string role);
            return kind switch
            {
                MainGameExploreAnomalyKind.Meteorite => new MainGameExploreDilemma
                {
                    Kind = kind,
                    ClusterKey = clusterKey,
                    Speaker = speaker,
                    Role = role,
                    Speech = $"{speaker} ({role}): \"We cleared the survey grid and picked up a iron-rich meteorite fragment in the regolith. "
                        + "Corporate wants it on the ledger, but the lab could use it for spare parts.\"",
                    OptionA = "Break it down for iron (+3 Iron)",
                    OptionB = "Bag it for Materials (+6 Materials)"
                },
                MainGameExploreAnomalyKind.Brine => new MainGameExploreDilemma
                {
                    Kind = kind,
                    ClusterKey = clusterKey,
                    Speaker = speaker,
                    Role = role,
                    Speech = $"{speaker} ({role}): \"There's a brine pocket under this strip — salty, but it's liquid. "
                        + "We can draw a little for the water tanks or seal it before it fouls the pumps.\"",
                    OptionA = "Draw a sample (+2 colony water)",
                    OptionB = "Seal the pocket (+2 Faith)"
                },
                _ => new MainGameExploreDilemma
                {
                    Kind = MainGameExploreAnomalyKind.Cave,
                    ClusterKey = clusterKey,
                    Speaker = speaker,
                    Role = role,
                    Speech = $"{speaker} ({role}): \"Shallow cave under the survey line — cold, stable, and wide enough to walk. "
                        + "We can stash gear inside or keep it open for a quick shelter line.\"",
                    OptionA = "Map the cave (reveal nearest ? pad)",
                    OptionB = "Shore the entrance (+4 Satisfaction)"
                }
            };
        }

        void PickAnomalyColonist(out string speaker, out string role)
        {
            foreach (var c in Roster)
            {
                if (c.Has(ColonistTrait.Surveyor) || c.Has(ColonistTrait.Scientist))
                {
                    speaker = c.Name;
                    role = RoleName(c.Traits);
                    return;
                }
            }
            if (Roster.Count > 0)
            {
                var c = Roster[Week % Roster.Count];
                speaker = c.Name;
                role = RoleName(c.Traits);
                return;
            }
            speaker = "Mara Voss";
            role = "Field lead";
        }

        public void ResolveExploreDilemma(int optionIndex)
        {
            var d = pendingExploreDilemma;
            if (d == null) return;
            pendingExploreDilemma = null;
            surveyAnomalyDone.Add(d.ClusterKey);
            string note;
            switch (d.Kind)
            {
                case MainGameExploreAnomalyKind.Meteorite when optionIndex == 0:
                    AddStock(MainGameResourceId.Iron, 3);
                    note = "Meteorite fragment cut into iron stock.";
                    break;
                case MainGameExploreAnomalyKind.Meteorite:
                    AddStock(MainGameResourceId.Minerals, 6);
                    note = "Meteorite fragment logged as salvage Materials.";
                    break;
                case MainGameExploreAnomalyKind.Brine when optionIndex == 0:
                    Water += 2;
                    note = "Brine sample topped up the water tanks a little.";
                    break;
                case MainGameExploreAnomalyKind.Brine:
                    Faith = Math.Min(100, Faith + 2);
                    note = "Brine pocket sealed — crew trusts you kept the pumps safe.";
                    break;
                case MainGameExploreAnomalyKind.Cave when optionIndex == 0:
                    note = CompleteReconRevealPad();
                    break;
                default:
                    Satisfaction = Math.Min(100, Satisfaction + 4);
                    note = "Cave entrance shored — the crew feels a bit safer out here.";
                    break;
            }
            LastPlanetNote = note;
            GameDevTV.RTS.UI.MainGameHUD.Instance?.ShowNote(new List<string> { note });
            MainGameController.Instance?.RefreshHandUnlocks();
            GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(this);
        }

        void CaptureExplore(MainGameColonySnapshot snap)
        {
            snap.exploreSaved = true;
            snap.reconShiftsLeft = reconShiftsLeft;
            snap.reconWillSummary = reconWillSummary;
            snap.surveyAnomalyDone.Clear();
            foreach (int k in surveyAnomalyDone) snap.surveyAnomalyDone.Add(k);
            var pending = pendingExploreDilemma;
            snap.pendingExploreKind = pending != null ? (int)pending.Kind : 0;
            snap.pendingExploreClusterKey = pending?.ClusterKey ?? 0;
        }

        void RestoreExplore(MainGameColonySnapshot snap)
        {
            reconShiftsLeft = 0;
            reconWillSummary = false;
            surveyAnomalyDone.Clear();
            pendingExploreDilemma = null;
            if (snap == null || !snap.exploreSaved) return;
            reconShiftsLeft = snap.reconShiftsLeft;
            reconWillSummary = snap.reconWillSummary;
            foreach (int k in snap.surveyAnomalyDone) surveyAnomalyDone.Add(k);
            if (snap.pendingExploreKind != 0)
            {
                pendingExploreDilemma = BuildAnomalyDilemma(snap.pendingExploreClusterKey);
                pendingExploreDilemma.Kind = (MainGameExploreAnomalyKind)snap.pendingExploreKind;
            }
        }

        void ResetExploreForNewRun()
        {
            reconShiftsLeft = 0;
            reconWillSummary = false;
            surveyAnomalyDone.Clear();
            pendingExploreDilemma = null;
        }

        /// <summary>Tests only — queues a scripted anomaly without a survey.</summary>
        public void DebugForceExploreDilemma(MainGameExploreAnomalyKind kind)
        {
            pendingExploreDilemma = BuildAnomalyDilemma(99);
            pendingExploreDilemma.Kind = kind;
        }
    }
}