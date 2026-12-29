using UnityEngine;
using GameDevTV.RTS.Units;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.UI;

namespace GameDevTV.RTS.Player
{
    public class ScoutingCardSO : BlueprintCardSO
        {
            public enum ScoutingType
            {
                OrbitalScan,      // Instantly reveal next sector
                PipelineBoost,    // Exploration 2x faster this round
                SurveyDrone,      // Deploy probe to scout ahead
                EmergencyCaches   // Flat Materials (always available safety net)
            }
    
            public ScoutingType scoutingType;
            public int materialsAmount = 0;

            [Tooltip("MainGame Survey Team: max tiles you can paint before ✓.")]
            public int surveyTileBudget = MainGameSurveyMission.DefaultTileBudget;
            [Tooltip("MainGame Survey Team: colony days to search a trail of surveyTileBudget hexes (scales with path length after ✓).")]
            public int surveyDays = MainGameSurveyMission.DefaultDays;
    
            public override string GetCardGoal()
            {
                return scoutingType switch
                {
                    ScoutingType.OrbitalScan => "EXPLORATION",
                    ScoutingType.PipelineBoost => "EXPLORATION",
                    ScoutingType.SurveyDrone => "EXPLORATION",
                    ScoutingType.EmergencyCaches => "MATERIALS",
                    _ => "SCOUTING"
                };
            }
    
            public override bool CanApply()
            {
                if (MainGameController.IsActive && scoutingType == ScoutingType.SurveyDrone)
                    return true;
                if (MainGameController.IsActive && scoutingType == ScoutingType.OrbitalScan)
                {
                    var colony = MainGameController.Instance?.Colony;
                    if (colony == null || !colony.WantsOrbitalScanCard()) return false;
                    return colony.Energy >= MainGameData.OrbitalScanEnergyCost;
                }

                if (!IsGateMet()) return false;
                if (!CanAffordMaterials()) return false;

                if (scoutingType == ScoutingType.EmergencyCaches || scoutingType == ScoutingType.PipelineBoost)
                {
                    return true;
                }

                var explorationMgr = Environment.ExplorationManager.Instance;
                if (explorationMgr == null) return false;

                // Orbital Scan opens the next locked sector even when no frontier "?" exists yet.
                if (scoutingType == ScoutingType.OrbitalScan)
                {
                    return explorationMgr.CanOrbitalScan();
                }

                if (!explorationMgr.HasFrontierNode(out _, out _)) return false;
                return explorationMgr.CanAffordExploration();
            }

            public override int GetMaterialsPlayCost()
            {
                if (MainGameController.IsActive && scoutingType == ScoutingType.SurveyDrone)
                    return 0;
                if (MainGameController.IsActive && scoutingType == ScoutingType.OrbitalScan)
                    return 0;

                if (MaterialsCost > 0) return MaterialsCost;
                return scoutingType switch
                {
                    ScoutingType.OrbitalScan => 50,
                    ScoutingType.SurveyDrone => 75,
                    ScoutingType.PipelineBoost => 50,
                    ScoutingType.EmergencyCaches => 0, // grants materials — keep free
                    _ => 50
                };
            }

            public override void Apply()
            {
                if (MainGameController.IsActive && scoutingType == ScoutingType.SurveyDrone)
                {
                    if (MainGamePrologueGlobe.Active) { MainGamePrologueGlobe.OpenForSurvey(MainGameController.Instance.Colony); return; }
                    int tiles = surveyTileBudget > 0 ? surveyTileBudget : MainGameSurveyMission.DefaultTileBudget;
                    int days = surveyDays > 0 ? surveyDays : MainGameSurveyMission.DefaultDays;
                    var mission = MainGameSurveyMission.Instance
                                  ?? new GameObject("MainGameSurveyMission").AddComponent<MainGameSurveyMission>();
                    // Markers before arm so cursor snap can see ice clicks on the same frame.
                    MainGameIceMarkers.Instance?.EnsureMarkersForActiveObjectives();
                    mission.BeginFromCard(tiles, days);
                    Debug.Log($"[MainGame] Survey Team card → pick a ?, paint up to {tiles} tiles / {days} days.");
                    return;
                }
                if (MainGameController.IsActive && scoutingType == ScoutingType.OrbitalScan)
                {
                    var colony = MainGameController.Instance?.Colony;
                    if (colony == null || !colony.WantsOrbitalScanCard()) return;
                    int cost = MainGameData.OrbitalScanEnergyCost;
                    if (!colony.TrySpendEnergy(cost))
                    {
                        MainGameHUD.Instance?.ShowNote(new System.Collections.Generic.List<string>
                        {
                            $"Orbital Scan needs {cost} camp energy (you have {colony.Energy}).",
                            "The camp pool refills as weeks pass — or scan the ? pin on the Globe."
                        });
                        return;
                    }
                    MainGameTimeLapse.RecordPlay();
                    string ping = MainGameIceMarkers.Instance != null
                        ? MainGameIceMarkers.Instance.PingNearestTarget()
                        : "No survey target.";
                    MainGameIceMarkers.Instance?.FlyCameraToNearestSurveyTarget(pulseMarker: false);
                    string signal = MainGameOrbitalSignal.ActivateFromScan();
                    MainGameHUD.Instance?.ShowNote(new System.Collections.Generic.List<string>
                    {
                        signal ?? $"Orbital Scan (−{cost} energy). {ping}",
                    });
                    MainGameController.Instance?.RefreshHandUnlocks();
                    return;
                }

                var explorationMgr = Environment.ExplorationManager.Instance;
    
                switch (scoutingType)
                {
                    case ScoutingType.OrbitalScan:
                        if (explorationMgr != null)
                        {
                            explorationMgr.TryOrbitalScan();
                        }
                        else
                        {
                            Debug.LogWarning("[Blueprint] Orbital Scan: No ExplorationManager found in scene!");
                        }
                        break;
    
                    case ScoutingType.PipelineBoost:
                        if (explorationMgr != null)
                        {
                            explorationMgr.BoostExplorationSpeed(2f, 60f);
                        }
                        Debug.Log("[Blueprint] Pipeline Boost: Exploration speed doubled for 60 seconds!");
                        break;
    
                    case ScoutingType.SurveyDrone:
                        if (explorationMgr != null)
                        {
                            explorationMgr.DeploySurveyDrone();
                        }
                        else
                        {
                            Debug.LogWarning("[Blueprint] Survey Drone: No ExplorationManager found in scene!");
                        }
                        break;
    
                    case ScoutingType.EmergencyCaches:
                        // Emergency Caches excluded during Colony Acts — earn via placement + week mining.
                        if (materialsAmount > 0
                            && (ColonyActManager.Instance == null || !ColonyActManager.Instance.IsRunActive))
                        {
                            int cur = Supplies.Materials.TryGetValue(Owner.Player1, out int m) ? m : 0;
                            Supplies.Materials[Owner.Player1] = cur + materialsAmount;
                            Supplies.RaiseMaterialsChanged(Owner.Player1, cur + materialsAmount);
                            Debug.Log($"[Blueprint] Emergency Caches: +{materialsAmount} Materials from salvage.");
                        }
                        break;
                }
            }
    
            public override bool IsGateMet()
            {
                if (scoutingType == ScoutingType.EmergencyCaches) return true;
                if (scoutingType == ScoutingType.PipelineBoost) return true;

                // MainGame Survey Team / Orbital Scan do not use sector unlock gates.
                if (MainGameController.IsActive
                    && (scoutingType == ScoutingType.OrbitalScan || scoutingType == ScoutingType.SurveyDrone))
                    return true;

                var sectorMgr = Environment.SectorManager.Instance;
                if (sectorMgr == null) return false;
                if (sectorMgr.GetNextLockedSectorIndex() < 0) return false;

                if (scoutingType == ScoutingType.OrbitalScan)
                {
                    return GenerationManager.CanUnlockNextMapSector();
                }

                return true;
            }
        }
}
