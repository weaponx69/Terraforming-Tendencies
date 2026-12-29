using System.Collections.Generic;
using GameDevTV.RTS.Player;
using GameDevTV.RTS.UI;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-408 stage 2 (Brian 2026-12-29): the Prologue runs on the same 3D Mars Globe loop as Ages I-V.
    /// Everything here is derived from existing step and survey flags; nothing new is saved.
    /// </summary>
    public static class MainGamePrologueGlobe
    {
        public const string PinId = "prologue-survey";

        public enum Survey { None, Ice, Minerals, SecondIce, Other }

        /// <summary>True while the Prologue uses the Globe loop (clean Globe layout only).</summary>
        public static bool Active
        {
            get
            {
                if (!Application.isPlaying || !MainGameController.IsActive) return false;
                var c = MainGameController.Instance.Colony;
                return c != null && !c.TerraformChapterActive && !c.ContractCancelled
                    && c.MainGameStep < MainGameData.MainGameSteps
                    && MainGamePlanetMapUI.CleanGlobe && !MainGameSpectate.IsActive;
            }
        }

        /// <summary>Shared gate: the Globe loop is live in the Prologue and in Ages I-V.</summary>
        public static bool GlobeLoopActive(MainGameColony c) =>
            c != null && !c.ContractCancelled && (c.TerraformChapterActive || Active);

        public static bool GlobeOpen => MainGamePlanetMapUI.IsShowing && Active;

        public static bool Searching => MainGameSurveyMission.Instance != null && MainGameSurveyMission.Instance.IsSearching;

        /// <summary>A survey is out and has not found its deposit yet.</summary>
        public static bool Scanning(MainGameColony c) => Searching && Current(c) != Survey.None;

        /// <summary>Which survey the Prologue is waiting on.</summary>
        public static Survey Wanted(MainGameColony c)
        {
            if (c == null) return Survey.None;
            switch (c.MainGameStep)
            {
                case 0: return Survey.Ice;
                case 2:
                    if (c.AnyPoweredOxygen() && !c.HasFinishedMaterialsMine() && !c.MaterialsMineUnderConstruction
                        && !c.HasSurveyedMineralsDeposit()) return Survey.Minerals;
                    break;
                case 4:
                    if (!c.SecondIceObjectiveFound && !c.SecondIceDrill()) return Survey.SecondIce;
                    break;
            }
            return Survey.None;
        }

        /// <summary>Set when the player asks for a survey outside the step order (Survey Team card, water warning).</summary>
        public static bool ExtraRequested;
        static Survey runningKind = Survey.None;
        static MainGameColony owner;

        static void Sync(MainGameColony c)
        {
            if (owner == c) return;
            owner = c;
            ExtraRequested = false;
            runningKind = Survey.None;
            RunningTile = -1;
            cachedTargetAt = -10f;
        }

        /// <summary>Tile the running survey was sent to (-1 when unknown, e.g. after a load).</summary>
        public static int RunningTile { get; private set; } = -1;
        static int cachedTarget = -1;
        static float cachedTargetAt = -10f;
        static Survey cachedTargetKind;

        public static int CachedTargetTile()
        {
            var c = MainGameController.Instance?.Colony;
            var k = c != null ? Current(c) : Survey.None;
            if (k != cachedTargetKind || Time.unscaledTime < cachedTargetAt || Time.unscaledTime >= cachedTargetAt + 0.5f)
            {
                cachedTargetKind = k;
                cachedTargetAt = Time.unscaledTime;
                cachedTarget = k == Survey.None ? -1 : TargetTile();
            }
            return cachedTarget;
        }

        public static Survey Current(MainGameColony c)
        {
            Sync(c);
            if (Searching)
            {
                if (runningKind == Survey.None)
                {
                    var w = Wanted(c);
                    runningKind = w != Survey.None ? w : c.MainGameStep <= 1 ? Survey.Ice : SecondIceEarly(c) ? Survey.SecondIce : c.MainGameStep == 2 ? Survey.Minerals : c.MainGameStep >= 4 ? Survey.SecondIce : Survey.Other;
                }
                // Once the deposit is found the team is only walking home.
                return Found(c, runningKind) ? Survey.None : runningKind;
            }
            runningKind = Survey.None;
            var want = Wanted(c);
            if (want != Survey.None) return want;
            if (!ExtraRequested) return Survey.None;
            return SecondIceEarly(c) ? Survey.SecondIce : Survey.Other;
        }

        /// <summary>HGW-407 pass 4: the second ice survey can open before step 4 (New Ice Signature card).</summary>
        static bool SecondIceEarly(MainGameColony c) =>
            c.MainGameStep < 4 && c.SecondIceSurveyOpen && !c.SecondIceObjectiveFound && !c.SecondIceDrill();

        public static string Title(Survey s) => s switch
        {
            Survey.Ice => "Possible Ice Signature",
            Survey.Minerals => "Possible Minerals Deposit",
            Survey.SecondIce => "New Ice Signature",
            _ => "Unexplored Survey Site"
        };

        public static string Detail(Survey s) => s switch
        {
            Survey.Ice => "Send the Survey Team to confirm water ice near camp.",
            Survey.Minerals => "Send the Survey Team to find Minerals for the Deep-Core Mining Laser.",
            Survey.SecondIce => "Send the Survey Team to confirm a second ice deposit.",
            _ => "Send the Survey Team to the nearest unexplored site near camp."
        };

        static readonly List<MainGameGlobeAnomalySave> pins = new();
        static readonly MainGameGlobeAnomalySave pin = new() { id = PinId, sectorIndex = 0, scanDaysTotal = 1f };

        /// <summary>The one Prologue ? pin, near Landing Basin. Not stored in the save.</summary>
        public static IReadOnlyList<MainGameGlobeAnomalySave> Pins(MainGameColony c)
        {
            pins.Clear();
            var s = Current(c);
            if (s == Survey.None) return pins;
            var home = MainGameMarsGlobe3D.SectorCoords[0];
            Vector2 off = s switch
            {
                Survey.Ice => new Vector2(16f, -14f),
                Survey.Minerals => new Vector2(-16f, -14f),
                Survey.SecondIce => new Vector2(0f, -20f),
                _ => new Vector2(18f, 0f)
            };
            pin.lonDeg = home.LonDeg + off.x;
            pin.latDeg = home.LatDeg + off.y;
            pin.name = Title(s);
            pin.type = (int)(s == Survey.Minerals ? MainGameGlobeAnomalyType.OreVein : MainGameGlobeAnomalyType.SubsurfaceIceAquifer);
            pin.scanDaysDone = Progress01();
            pins.Add(pin);
            return pins;
        }

        static float progressTotal;
        public static float Progress01()
        {
            var m = MainGameSurveyMission.Instance;
            if (m == null || !m.IsSearching) { progressTotal = 0f; return 0f; }
            float left = m.RemainingMissionSeconds();
            if (left > progressTotal) progressTotal = left;
            return progressTotal <= 0f ? 0f : Mathf.Clamp01(1f - left / progressTotal);
        }

        // ── Scan wiring (independent of where the ? is drawn; the regional view reuses these) ──

        /// <summary>Local board tile the current Prologue survey targets, or -1.</summary>
        public static int TargetTile()
        {
            var markers = MainGameIceMarkers.Instance;
            if (markers == null) return -1;
            markers.EnsureMarkersForActiveObjectives();
            return markers.TryGetNearestSurveyBoardTile(out int tile, out _) ? tile : -1;
        }

        /// <summary>True once that survey's deposit has been revealed.</summary>
        public static bool Found(MainGameColony c, Survey k) => k switch
        {
            Survey.Ice => c.MainGameStep > 0,
            Survey.Minerals => c.HasSurveyedMineralsDeposit(),
            Survey.SecondIce => c.SecondIceObjectiveFound,
            _ => false
        };

        /// <summary>Starts the existing Survey Team mission on <paramref name="tile"/> (default: the current survey's target).</summary>
        public static bool StartSurvey(MainGameColony c, out string why, int tile = -1)
        {
            why = "";
            if (c == null) return false;
            var mission = MainGameSurveyMission.Instance ?? new GameObject("MainGameSurveyMission").AddComponent<MainGameSurveyMission>();
            if (mission.IsSearching)
            {
                if (Scanning(c)) return true;
                why = "The last Survey Team is still walking home. Advance time and try again.";
                return false;
            }
            if (tile < 0) tile = TargetTile();
            if (tile < 0)
            {
                why = "No survey sites left near camp.";
                ExtraRequested = false;
                return false;
            }
            int tiles = MainGameSurveyMission.DefaultTileBudget, days = MainGameSurveyMission.DefaultDays;
            var deck = CardDeckController.Instance;
            if (deck != null)
                foreach (var card in deck.Hand)
                    if (card is ScoutingCardSO sc && sc.scoutingType == ScoutingCardSO.ScoutingType.SurveyDrone)
                    {
                        if (sc.surveyTileBudget > 0) tiles = sc.surveyTileBudget;
                        if (sc.surveyDays > 0) days = sc.surveyDays;
                        break;
                    }
            var kind = Current(c);
            RunningTile = -1;
            mission.BeginFromCard(tiles, days);
            var scan = MainGameDroneScan.Instance;
            if (scan == null || !scan.AwaitingMarkPick)
            {
                why = c.TryExplainSurveyTeamBlock(days, out string block) && !string.IsNullOrEmpty(block) ? block : "The Survey Team can't go out right now.";
                return false;
            }
            runningKind = kind == Survey.None ? Survey.Other : kind;
            RunningTile = tile;
            if (!scan.SendTeamToGlobeTarget(tile))
            {
                scan.SetScanMode(false);
                RunningTile = -1;
                why = "The Survey Team can't reach that site from camp.";
                return false;
            }
            ExtraRequested = false;
            return true;
        }

        /// <summary>Survey Team card or a decision card: go to the Globe with the ? pin selected.</summary>
        public static void OpenForSurvey(MainGameColony c)
        {
            Sync(c);
            if (Wanted(c) == Survey.None && !Searching) ExtraRequested = true;
            MainGamePlanetMapUI.Open();
            // The player picks the ? on the regional map.
            MainGamePlanetMapUI.Instance?.OpenRegionView();
        }

        public static string ClockText(MainGameColony c)
        {
            var clk = MainGameTimeLapse.Instance;
            if (clk == null || c == null) return "";
            double h = MainGameTimeline.AbsoluteNow(c, clk) / MainGameTimeLapse.SecondsPerHour;
            int day = (int)(h / 24.0) + 1;
            int hh = (int)(h % 24.0);
            int mm = (int)((h - System.Math.Floor(h)) * 60.0);
            return $"DAY {day}  ·  {hh:00}:{mm:00}";
        }

        static readonly List<MainGameTimeline.Mark> marks = new();
        static float nextEtaAt;
        static double nextEta = -1;
        static string nextLabel = "";

        /// <summary>Game seconds until the next job finishes (-1 when none), cached briefly.</summary>
        public static double NextJobIn(MainGameColony c, out string label)
        {
            var clk = MainGameTimeLapse.Instance;
            if (clk != null && Time.unscaledTime >= nextEtaAt)
            {
                nextEtaAt = Time.unscaledTime + 0.5f;
                MainGameTimeline.Collect(c, clk, marks);
                double now = MainGameTimeline.AbsoluteNow(c, clk);
                nextEta = -1; nextLabel = "";
                foreach (var m in marks)
                {
                    if (m.Kind != MainGameTimeline.MarkKind.CardJob || m.AbsoluteSeconds <= now) continue;
                    double d = m.AbsoluteSeconds - now;
                    if (nextEta < 0 || d < nextEta) { nextEta = d; nextLabel = m.Label; }
                }
            }
            label = nextLabel;
            return nextEta;
        }

        /// <summary>A wait short enough to just let the 1x camp clock finish it.</summary>
        public static bool ShortWait(MainGameColony c)
        {
            if (c.ShipJobActive || c.CableJobActive || c.MaterialsMineUnderConstruction) return false;
            double d = NextJobIn(c, out _);
            return d >= 0 && d <= 30.0;
        }

        public static bool WorkPending(MainGameColony c) =>
            Searching || c.Board.Sites.Count > 0 || c.ShipJobActive || c.CableJobActive || c.MaterialsMineUnderConstruction;
    }
}
