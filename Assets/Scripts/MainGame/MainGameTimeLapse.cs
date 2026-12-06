using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using Debug = UnityEngine.Debug;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Frostpunk-style MainGame time-lapse. Speed buttons drive <see cref="Time.timeScale"/>
    /// so animations, building, movement, and week ticks all share one clock.
    /// Each colony week is <see cref="MainGameColonyTime.DaysPerWeek"/> colony days on the bar
    /// (survey overage + build progress); End Week still closes whole weeks for economy.
    /// Default: <b>paused</b> (timeScale 0). Space toggles pause.
    /// </summary>
    public class MainGameTimeLapse : MonoBehaviour
    {
        public static MainGameTimeLapse Instance { get; private set; }

        public enum Speed
        {
            Pause = 0,
            Slow = 1,
            Normal = 2,
            Fast = 3,
            Faster = 4
        }

        /// <summary>Scaled seconds per colony week at Normal (1×).</summary>
        public const float SecondsPerWeekNormal = 20f;

        public Speed CurrentSpeed { get; private set; } = Speed.Pause;
        public float WeekProgress01 { get; private set; }

        Speed speedBeforePause = Speed.Normal;
        Speed speedBeforeBriefing = Speed.Pause;
        float weekAccum;
        bool spaceLatch;
        bool appliedScale;
        bool briefingHold;
        bool runEnded;

        // Play budget (item 15): 3 plays while paused, then exactly one colony day, then paused again.
        readonly MainGamePlayBudget plays = new();
        bool dayStepPending;
        bool dayStepActive;
        float dayStepLeft;
        float runSinceSpend;
        bool stayPausedAfterBriefing;
        /// <summary>Pause-choice (t691u): true when the player picked Next shift on the report (survives a following Upgrade screen).</summary>
        bool runWhenHoldReleases;

        /// <summary>Plays left before the clock moves one day. Free while the clock runs.</summary>
        public int PlaysLeft => plays.Left;
        public bool DayStepPending => dayStepPending;
        public bool DayStepActive => dayStepActive;

        /// <summary>Scaled seconds in one colony day.</summary>
        public static float SecondsPerColonyDay => SecondsPerWeekNormal / MainGameColonyTime.DaysPerWeek;

        /// <summary>The corporation cancelled the contract. The clock stays stopped.</summary>
        public bool RunEnded => runEnded;

        public static float MultiplierFor(Speed speed) => speed switch
        {
            Speed.Pause => 0f,
            Speed.Slow => 0.5f,
            Speed.Normal => 1f,
            Speed.Fast => 2f,
            Speed.Faster => 4f,
            _ => 1f
        };

        public bool IsPaused => CurrentSpeed == Speed.Pause;

        /// <summary>A crisis cutscene holds the clock until the player dismisses it.</summary>
        public void HoldForBriefing(bool hold)
        {
            if (runEnded)
            {
                CurrentSpeed = Speed.Pause;
                ApplyTimeScale();
                return;
            }

            if (hold)
            {
                if (briefingHold) return;
                if (dayStepActive)
                {
                    // The day step ran into a shift end: the report shows, and the clock stays paused after it.
                    dayStepActive = false;
                    stayPausedAfterBriefing = true;
                    plays.Refill();
                    speedBeforeBriefing = Speed.Pause;
                }
                else
                    speedBeforeBriefing = CurrentSpeed;
                briefingHold = true;
                CurrentSpeed = Speed.Pause;
                ApplyTimeScale();
                return;
            }

            ReleaseBriefingHold();
        }

        /// <summary>Dismiss a report or opening briefing. A day-step that crossed a shift stays paused; other briefings resume as before. Next shift clears that and runs.</summary>
        public void ReleaseBriefingHold()
        {
            if (!briefingHold || runEnded) return;
            briefingHold = false;
            if (stayPausedAfterBriefing && !runWhenHoldReleases)
            {
                stayPausedAfterBriefing = false;
                runWhenHoldReleases = false;
                CurrentSpeed = Speed.Pause;
                ApplyTimeScale();
                GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
                return;
            }
            stayPausedAfterBriefing = false;
            runWhenHoldReleases = false;
            Speed resume = speedBeforeBriefing != Speed.Pause
                ? speedBeforeBriefing
                : speedBeforePause != Speed.Pause ? speedBeforePause : Speed.Normal;
            SetSpeed(resume);
        }

        /// <summary>Close the Upgrade screen: the clock stays paused so the shift report and the changes can be read.</summary>
        public void ReleaseBriefingHoldStayPaused()
        {
            if (runEnded) return;
            runWhenHoldReleases = false;
            if (briefingHold) stayPausedAfterBriefing = true;
            ReleaseBriefingHold();
            if (!IsPaused && !runEnded)
            {
                CurrentSpeed = Speed.Pause;
                ApplyTimeScale();
                GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
            }
        }

        /// <summary>Pause-choice (t691u): the shift report's Pause button. Close the hold and leave the clock stopped.</summary>
        public void ReleaseBriefingHoldPaused()
        {
            runWhenHoldReleases = false;
            stayPausedAfterBriefing = true;
            if (briefingHold) ReleaseBriefingHold();
            else if (!runEnded)
            {
                CurrentSpeed = Speed.Pause;
                ApplyTimeScale();
                GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
            }
        }

        /// <summary>Pause-choice (t691u): the shift report's Next shift button. Close the hold and run the clock into the next shift.</summary>
        public void ReleaseBriefingHoldAndRun()
        {
            if (runEnded) return;
            stayPausedAfterBriefing = false;
            runWhenHoldReleases = false;
            briefingHold = false;
            Speed resume = speedBeforeBriefing != Speed.Pause
                ? speedBeforeBriefing
                : speedBeforePause != Speed.Pause ? speedBeforePause : Speed.Normal;
            SetSpeed(resume);
        }

        /// <summary>Remember Next shift if an Upgrade screen takes over the hold after the report closes.</summary>
        public void ArmRunWhenHoldReleases() => runWhenHoldReleases = !runEnded;

        /// <summary>Upgrade Done: run the clock only if the report's Next shift armed it; otherwise stay paused (t672u / t691u).</summary>
        public void ReleaseBriefingHoldHonoringChoice()
        {
            if (runWhenHoldReleases) ReleaseBriefingHoldAndRun();
            else ReleaseBriefingHoldStayPaused();
        }

        /// <summary>Contract cancelled. Pause stays on; speed and Space cannot resume the run.</summary>
        public void EndRun()
        {
            runEnded = true;
            dayStepPending = false;
            dayStepActive = false;
            briefingHold = true;
            CurrentSpeed = Speed.Pause;
            ApplyTimeScale();
            GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
        }

        /// <summary>After the contract victory overlay is dismissed, the terraform chapter can run.</summary>
        public void ResumeAfterContractVictory()
        {
            runEnded = false;
            briefingHold = false;
            // Keep Playing (Brian t654u): the colony carries on, but the clock stays paused until the player runs it.
            CurrentSpeed = Speed.Pause;
            ApplyTimeScale();
            GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
        }

        /// <summary>Save (PK item 16): how far into the current shift the clock is.</summary>
        internal float SavedWeekAccum => weekAccum;

        /// <summary>Load (PK item 16): same plays and shift progress, clock paused, no briefing hold.</summary>
        internal void RestoreFromSave(int playsLeft, float savedWeekAccum, bool ended)
        {
            runEnded = ended;
            briefingHold = false;
            stayPausedAfterBriefing = false;
            runWhenHoldReleases = false;
            dayStepPending = false;
            dayStepActive = false;
            dayStepLeft = 0f;
            plays.RestoreFromSave(playsLeft);
            weekAccum = Mathf.Clamp(savedWeekAccum, 0f, SecondsPerWeekNormal * 0.999f);
            WeekProgress01 = Mathf.Clamp01(weekAccum / SecondsPerWeekNormal);
            CurrentSpeed = Speed.Pause;
            speedBeforePause = Speed.Normal;
            speedBeforeBriefing = Speed.Pause;
            ApplyTimeScale();
            GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
        }

        /// <summary>New run in the same Play session: clear the ended-run lock.</summary>
        public void ResetForNewRun()
        {
            runEnded = false;
            briefingHold = false;
            ResetPlayBudget();
            weekAccum = 0f;
            WeekProgress01 = 0f;
            CurrentSpeed = Speed.Pause;
            speedBeforePause = Speed.Normal;
            speedBeforeBriefing = Speed.Pause;
            ApplyTimeScale();
            GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
        }

        void Awake()
        {
            Instance = this;
            CurrentSpeed = Speed.Pause;
            speedBeforePause = Speed.Normal;
            ApplyTimeScale();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            // Don't leave the Editor/Play session frozen if this object dies while paused.
            if (appliedScale && Mathf.Approximately(Time.timeScale, 0f))
                Time.timeScale = 1f;
        }

        void OnDisable()
        {
            if (appliedScale && IsPaused)
                Time.timeScale = 1f;
        }

        void Update()
        {
            if (!MainGameController.IsActive) return;

            // Week report dismissed but latch stuck — otherwise 1x/2x and the week bar never move.
            if (briefingHold && !runEnded && !BriefingStillVisible())
                ReleaseBriefingHold();

            HandleSpaceToggle();
            TickPendingDayStep();

            float mult = MultiplierFor(CurrentSpeed);
            if (mult <= 0f)
            {
                WeekProgress01 = Mathf.Clamp01(weekAccum / SecondsPerWeekNormal);
                return;
            }

            // Survey Team days tick independently in MainGameSurveyMission; weeks keep advancing.

            // Time.deltaTime already includes timeScale, so Slow/Fast match animations & builds.
            weekAccum += Time.deltaTime;
            WeekProgress01 = Mathf.Clamp01(weekAccum / SecondsPerWeekNormal);
            AdvancePlayClock(Time.deltaTime);

            int weekSafety = 0;
            var weekSw = Stopwatch.StartNew();
            while (weekAccum >= SecondsPerWeekNormal && weekSafety < 50)
            {
                weekAccum -= SecondsPerWeekNormal;
                weekSafety++;
                // PK 31: the week bar rolling is time passing; an on-foot Survey Team keeps walking.
                MainGameSurveyMission.AutoWeekRoll = true;
                try { MainGameController.Instance?.EndWeek(); }
                finally { MainGameSurveyMission.AutoWeekRoll = false; }
            }

            weekSw.Stop();
            if (weekSw.Elapsed.TotalMilliseconds > 2.0)
                Debug.LogWarning(
                    $"[MainGameTimeLapse] EndWeek loop exceeded 2ms: {weekSw.Elapsed.TotalMilliseconds:F2}ms " +
                    $"iterations={weekSafety} weekAccum={weekAccum:F3}");

            if (weekAccum < SecondsPerWeekNormal)
                WeekProgress01 = Mathf.Clamp01(weekAccum / SecondsPerWeekNormal);

            if (mult > 0f)
            {
                MainGameConstruction.RequestTimeLapseTick();
                MainGameConstruction.TickAllFromTimeLapse();
            }
        }

        void HandleSpaceToggle()
        {
            if (Keyboard.current == null) return;
            bool down = Keyboard.current.spaceKey.wasPressedThisFrame;
            if (!down)
            {
                spaceLatch = false;
                return;
            }
            if (spaceLatch || briefingHold) return;
            if (GameDevTV.RTS.UI.PauseMenuUI.IsOpen || GameDevTV.RTS.UI.MainMenuUI.IsOpen) return;
            spaceLatch = true;
            TogglePause();
        }

        public void TogglePause()
        {
            if (runEnded) return;
            if (briefingHold && BriefingStillVisible()) return;
            if (CurrentSpeed == Speed.Pause)
                SetSpeed(speedBeforePause == Speed.Pause ? Speed.Normal : speedBeforePause);
            else
            {
                speedBeforePause = CurrentSpeed;
                SetSpeed(Speed.Pause);
            }
            GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
        }

        public void SetSpeed(Speed speed)
        {
            if (runEnded) return;
            if (dayStepActive)
            {
                // The player took the clock back (Space / speed button) before the day finished.
                dayStepActive = false;
                plays.Refill();
            }
            dayStepPending = false;
            if (speed != Speed.Pause)
            {
                speedBeforePause = speed;
                // Week report latched pause without a visible card — don't block 1x / 2x.
                if (briefingHold && !BriefingStillVisible())
                    ReleaseBriefingHold();
            }
            CurrentSpeed = speed;
            ApplyTimeScale();
            GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
        }

        static bool BriefingStillVisible() =>
            GameDevTV.RTS.UI.MainGameHUD.Instance != null
            && GameDevTV.RTS.UI.MainGameHUD.Instance.BriefingBlocksClicks;

        /// <summary>Call from the places a play succeeds. Free unless MainGame is on and the clock is paused.</summary>
        public static void RecordPlay()
        {
            if (!MainGameController.IsActive) return;
            Instance?.NotePlay();
        }

        /// <summary>
        /// One play while paused (building placed, Orbital Scan, research begun, Survey Team out).
        /// The third empties the budget and queues one colony day. Plays while the clock runs are free.
        /// </summary>
        public void NotePlay()
        {
            if (runEnded || !IsPaused) return;
            // A menu that froze a running clock does not make the play a paused one.
            if (GameDevTV.RTS.UI.PauseMenuUI.IsOpen && GameDevTV.RTS.UI.PauseMenuUI.OpenedWhileRunning) return;
            runSinceSpend = 0f;
            bool emptied = plays.Spend();
            if (emptied)
                dayStepPending = true;
            GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
        }

        /// <summary>Start the queued day once nothing else holds the clock (report, Upgrade screen, pause menu).</summary>
        public void TickPendingDayStep()
        {
            if (!dayStepPending || runEnded || !IsPaused || briefingHold) return;
            if (GameDevTV.RTS.UI.PauseMenuUI.IsOpen || GameDevTV.RTS.UI.MainMenuUI.IsOpen) return;
            dayStepPending = false;
            dayStepActive = true;
            dayStepLeft = SecondsPerColonyDay;
            // Run at 1x without touching the speed the player last chose.
            CurrentSpeed = Speed.Normal;
            ApplyTimeScale();
            GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
        }

        /// <summary>Running time (scaled seconds): ends the day step, and refills the budget after a full day.</summary>
        public void AdvancePlayClock(float scaledSeconds)
        {
            if (dayStepActive)
            {
                dayStepLeft -= scaledSeconds;
                if (dayStepLeft <= 0f)
                {
                    dayStepActive = false;
                    plays.Refill();
                    CurrentSpeed = Speed.Pause;
                    ApplyTimeScale();
                    GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
                }
                return;
            }
            if (plays.IsFull) return;
            runSinceSpend += scaledSeconds;
            if (runSinceSpend >= SecondsPerColonyDay)
            {
                runSinceSpend = 0f;
                plays.Refill();
            }
        }

        void ResetPlayBudget()
        {
            plays.Refill();
            dayStepPending = false;
            dayStepActive = false;
            stayPausedAfterBriefing = false;
            runWhenHoldReleases = false;
            runSinceSpend = 0f;
        }

        void ApplyTimeScale()
        {
            Time.timeScale = MultiplierFor(CurrentSpeed);
            appliedScale = true;
        }

        /// <summary>Called when a shift ends (the week bar completed): time moved, so the play budget refills.</summary>
        public void NotifyManualEndWeek()
        {
            plays.Refill();
            dayStepPending = false;
            weekAccum = 0f;
            WeekProgress01 = 0f;
        }

        /// <summary>Survey paint overage — advance colony clock by whole or fractional days (may trigger End Week).</summary>
        public void AdvanceColonyDays(float days, int maxEndWeeksThisCall = 24)
        {
            if (runEnded || !MainGameController.IsActive || days <= 0.0001f) return;
            float daySec = SecondsPerWeekNormal / MainGameColonyTime.DaysPerWeek;
            weekAccum += daySec * days;
            int safety = 0;
            int cap = Mathf.Clamp(maxEndWeeksThisCall, 1, 24);
            while (weekAccum >= SecondsPerWeekNormal && safety < cap)
            {
                weekAccum -= SecondsPerWeekNormal;
                safety++;
                MainGameSurveyMission.AutoWeekRoll = true;
                try { MainGameController.Instance?.EndWeek(); }
                finally { MainGameSurveyMission.AutoWeekRoll = false; }
            }

            if (weekAccum < SecondsPerWeekNormal)
                WeekProgress01 = Mathf.Clamp01(weekAccum / SecondsPerWeekNormal);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
        }

        public string SpeedLabel()
        {
            if (runEnded)
            {
                var c = MainGameController.Instance?.Colony;
                bool won = c != null && !c.ContractCancelled && c.MainGameStep >= MainGameData.MainGameSteps;
                if (c != null && c.TerraformChapterActive) return "TERRAFORMING";
                return won ? "CONTRACT COMPLETE" : "CONTRACT CANCELLED";
            }
            return CurrentSpeed switch
            {
                Speed.Pause => "PAUSED (Space to resume)",
                Speed.Slow => "0.5x Slow",
                Speed.Normal => "1x Normal",
                Speed.Fast => "2x Fast",
                Speed.Faster => "4x Faster",
                _ => "1x"
            };
        }
    }
}
