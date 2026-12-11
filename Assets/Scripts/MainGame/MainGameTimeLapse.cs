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
            Faster = 4,
            Fastest = 5,
            // Timeline hold only (Brian t281u): much faster hold speeds.
            Warp = 6,
            Hyper = 7
        }

        // ── PK item 37 (Brian t122u): 1x is real time. The colony clock counts game seconds on a 24 h day and a
        // 7-day week; 10x/100x/1000x multiply it. Visual Time.timeScale is capped so physics and animation stay sane. ──
        public const float SecondsPerHour = 3600f;
        public const float SecondsPerDay = 24f * SecondsPerHour;
        /// <summary>Game seconds in one shift: a workday's 8 work hours (the break and the night are off duty).</summary>
        public const float SecondsPerShiftNormal = 8f * SecondsPerHour;
        /// <summary>Game seconds per colony week: 7 days of 24 h. The weekly settlement (report, shuttle, storm, research,
        /// contract, the weekly yields) still runs once per week.</summary>
        public const float SecondsPerWeekNormal = SecondsPerDay * MainGameColonyTime.DaysPerWeek;
        /// <summary>A new run starts on Day 1 at 08:00, the start of the first workday.</summary>
        public const float NewRunStartSeconds = 8f * SecondsPerHour;
        /// <summary>Most Time.timeScale the visuals get; above it the sim outpaces them and walkers snap.</summary>
        public const float VisualTimeScaleCap = 10f;
        /// <summary>The third paused play runs this much game time (one hour) at 1000x, then pauses again.</summary>
        public const float PlayStepSeconds = SecondsPerHour;
        /// <summary>Game seconds the colony clock moved this frame (0 while paused). Sim timers use this, not Time.deltaTime.</summary>
        public static float GameDelta { get; private set; }
        public bool SimOutpacesVisuals => MultiplierFor(CurrentSpeed) > VisualTimeScaleCap;

        public Speed CurrentSpeed { get; private set; } = Speed.Pause;
        public float WeekProgress01 { get; private set; }

        Speed speedBeforePause = Speed.Normal;
        Speed speedBeforeBriefing = Speed.Pause;
        double weekAccum = NewRunStartSeconds;
        /// <summary>0-6: which day of the week the clock is in.</summary>
        public int DayIndex => Mathf.Clamp((int)(weekAccum / SecondsPerDay), 0, (int)MainGameColonyTime.DaysPerWeek - 1);
        /// <summary>Hour of day, 0-24 (fractional).</summary>
        public float HourOfDay => (float)((weekAccum - DayIndex * (double)SecondsPerDay) / SecondsPerHour);
        public bool IsWorkTime => MainGameWorkday.IsWorkHour(HourOfDay);
        public bool OnBreak => HourOfDay >= 12f && HourOfDay < 13f;
        public double WeekSeconds => weekAccum;

        /// <summary>Move the colony clock: every whole hour passed ticks the colony (upkeep, work), a full week ends the week.</summary>
        public void AdvanceGameSeconds(double seconds)
        {
            int guard = 0;
            while (seconds > 1e-9 && guard++ < 100000)
            {
                double nextHour = (System.Math.Floor(weekAccum / SecondsPerHour + 1e-9) + 1.0) * SecondsPerHour;
                double step = System.Math.Min(seconds, nextHour - weekAccum);
                weekAccum += step;
                seconds -= step;
                if (weekAccum + 1e-6 < nextHour) break;
                weekAccum = nextHour;
                int hourEnded = ((int)System.Math.Round(nextHour / SecondsPerHour) - 1) % 24;
                var ctrl = MainGameController.Instance;
                if (ctrl != null && ctrl.Colony != null && ctrl.Colony.TickHour(hourEnded))
                    ctrl.StoryCheckAndAnnounce();
                if (weekAccum >= SecondsPerWeekNormal - 1e-6)
                {
                    weekAccum = 0.0;
                    MainGameSurveyMission.AutoWeekRoll = true;
                    try { ctrl?.EndWeek(); }
                    finally { MainGameSurveyMission.AutoWeekRoll = false; }
                    if (runEnded || IsPaused) break; // a report holds the clock: the rest of this frame waits
                }
            }
            WeekProgress01 = Mathf.Clamp01((float)(weekAccum / SecondsPerWeekNormal));
        }
        bool appliedScale;
        bool briefingHold;
        bool runEnded;
        /// <summary>True while a speed button / hold key is driving the clock (jog shuttle).</summary>
        bool jogHeld;
        enum JogSource : byte { None, Pointer, Keyboard }
        JogSource jogSource;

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
        public static float SecondsPerColonyDay => SecondsPerDay;

        /// <summary>The corporation cancelled the contract. The clock stays stopped.</summary>
        public bool RunEnded => runEnded;

        public static float MultiplierFor(Speed speed) => speed switch
        {
            Speed.Pause => 0f,
            Speed.Slow => 1f, // retired 0.5x: plays as 1x
            Speed.Normal => 1f,
            Speed.Fast => 10f,
            Speed.Faster => 100f,
            Speed.Fastest => 1000f,
            Speed.Warp => 10000f,
            Speed.Hyper => 100000f,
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
        internal float SavedWeekAccum => (float)weekAccum;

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
            // Saves from before the real-time clock kept a 20 s (or 140 s) week: keep the same fraction of the week.
            double saved = savedWeekAccum;
            if (saved > 0.0 && saved < 200.0) saved = saved / 20.0 * SecondsPerWeekNormal;
            weekAccum = System.Math.Max(0.0, System.Math.Min(saved, SecondsPerWeekNormal * 0.999));
            WeekProgress01 = Mathf.Clamp01((float)(weekAccum / SecondsPerWeekNormal));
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
            weekAccum = NewRunStartSeconds;
            WeekProgress01 = 0f;
            CurrentSpeed = Speed.Pause;
            speedBeforePause = Speed.Normal;
            speedBeforeBriefing = Speed.Pause;
            CancelJump();
            jogHeld = false;
            jogSource = JogSource.None;
            MainGameTimeline.ClearComms();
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

            HandleJogInput();
            TickPendingDayStep();

            // Card timeline jump: catch up in capped hour chunks (never one-frame scrub).
            if (jumpActive)
            {
                GameDelta = 0f;
                TickJumpCatchUp();
                WeekProgress01 = Mathf.Clamp01((float)(weekAccum / SecondsPerWeekNormal));
                return;
            }

            float mult = MultiplierFor(CurrentSpeed);
            if (mult <= 0f)
            {
                GameDelta = 0f;
                WeekProgress01 = Mathf.Clamp01((float)(weekAccum / SecondsPerWeekNormal));
                return;
            }

            // PK item 37 (t122u): game seconds = real seconds x speed. A long frame is capped so a hitch at 1000x
            // cannot swallow hours. Walking, scanning and building all read GameDelta.
            // A long frame is capped at 0.1 s so a hitch cannot swallow hours. The timeline-hold speeds
            // (10,000x / 100,000x) keep real time instead (up to 0.25 s) so they stay 10,000x / 100,000x when the
            // frame rate dips; the hour loop below still ticks the colony once per game hour.
            float realCap = jogStopAbs >= 0 && mult > 1000f ? 0.25f : 0.1f;
            float real = Mathf.Min(Time.unscaledDeltaTime, realCap);
            GameDelta = real * mult;
            // Timeline hold (PK 'Time bar hold-to-run'): run at the picked speed but stop exactly on the target.
            if (jogStopAbs >= 0)
            {
                double remain = jogStopAbs - AbsoluteGameSeconds;
                if (remain <= 0.01)
                {
                    GameDelta = 0f;
                    EndJog();
                    WeekProgress01 = Mathf.Clamp01((float)(weekAccum / SecondsPerWeekNormal));
                    return;
                }
                if (GameDelta > remain) GameDelta = (float)remain;
            }
            var weekSw = Stopwatch.StartNew();
            AdvanceGameSeconds(GameDelta);
            AdvancePlayClock(GameDelta);
            weekSw.Stop();
            if (weekSw.Elapsed.TotalMilliseconds > 4.0)
                Debug.LogWarning($"[MainGameTimeLapse] clock step took {weekSw.Elapsed.TotalMilliseconds:F2}ms weekAccum={weekAccum:F0}");

            if (mult > 0f)
            {
                MainGameConstruction.RequestTimeLapseTick();
                MainGameConstruction.TickAllFromTimeLapse();
            }
            if (jogStopAbs >= 0 && AbsoluteGameSeconds >= jogStopAbs - 0.01)
                EndJog();
        }

        double jogStopAbs = -1;
        /// <summary>Absolute colony time a timeline hold is running to, or -1.</summary>
        public double JogStopAbsolute => jogStopAbs;

        /// <summary>
        /// Timeline hold (t271u): run forward at <paramref name="speed"/> and stop on <paramref name="absoluteTarget"/>.
        /// Forward only: a target at or behind now does nothing. Returns true while the clock is running there.
        /// </summary>
        public bool BeginJogTo(Speed speed, double absoluteTarget)
        {
            if (absoluteTarget <= AbsoluteGameSeconds + 0.5)
            {
                if (jogStopAbs >= 0) EndJog();
                return false;
            }
            if (jumpActive) CancelJump();
            if (!jogHeld || jogSource != JogSource.Pointer || CurrentSpeed != speed)
                BeginJog(speed, fromPointer: true);
            if (!jogHeld) return false;
            jogStopAbs = absoluteTarget;
            return true;
        }

        /// <summary>Hold-to-run jog shuttle (HUD speed buttons + Space / 1–4). Release pauses.</summary>
        public bool JogActive => jogHeld;

        /// <summary>Start advancing at <paramref name="speed"/> while the control is held.</summary>
        public void BeginJog(Speed speed, bool fromPointer = false)
        {
            if (runEnded || speed == Speed.Pause)
            {
                EndJog();
                return;
            }
            if (briefingHold && BriefingStillVisible()) return;
            if (GameDevTV.RTS.UI.PauseMenuUI.IsOpen || GameDevTV.RTS.UI.MainMenuUI.IsOpen) return;
            jogHeld = true;
            jogStopAbs = -1; // BeginJogTo sets its stop after this
            jogSource = fromPointer ? JogSource.Pointer : JogSource.Keyboard;
            SetSpeed(speed);
        }

        /// <summary>Release the jog shuttle — clock returns to pause.</summary>
        public void EndJog()
        {
            jogSource = JogSource.None;
            jogStopAbs = -1;
            if (runEnded)
            {
                jogHeld = false;
                return;
            }
            jogHeld = false;
            if (!IsPaused) SetSpeed(Speed.Pause);
            else GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
        }

        void HandleJogInput()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (briefingHold || GameDevTV.RTS.UI.PauseMenuUI.IsOpen || GameDevTV.RTS.UI.MainMenuUI.IsOpen)
            {
                if (jogHeld) EndJog();
                return;
            }

            // Keyboard jog: hold Space / 1–4. Pointer jog is owned by the HUD buttons.
            Speed? keySpeed = null;
            if (kb.digit4Key.isPressed || kb.numpad4Key.isPressed) keySpeed = Speed.Fastest;
            else if (kb.digit3Key.isPressed || kb.numpad3Key.isPressed) keySpeed = Speed.Faster;
            else if (kb.digit2Key.isPressed || kb.numpad2Key.isPressed) keySpeed = Speed.Fast;
            else if (kb.digit1Key.isPressed || kb.numpad1Key.isPressed)
                keySpeed = Speed.Normal;
            else if (kb.spaceKey.isPressed)
                // Brian t411u (2026-12-11): held Space runs at the HOLD SPEED picked on the bottom timeline (was 1x).
                keySpeed = GameDevTV.RTS.UI.MainGameTimelineUI.RunSpeed;

            if (keySpeed != null)
            {
                if (jogSource != JogSource.Pointer && (!jogHeld || CurrentSpeed != keySpeed.Value))
                    BeginJog(keySpeed.Value, fromPointer: false);
            }
            else if (jogSource == JogSource.Keyboard)
                EndJog();
        }

        public void TogglePause()
        {
            if (runEnded) return;
            if (briefingHold && BriefingStillVisible()) return;
            // Jog-shuttle model: II stops. A second tap while paused starts a short 1x jog latch
            // only via BeginJog from buttons/keys — II itself only stops.
            if (jogHeld || !IsPaused)
                EndJog();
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
            if (speed == Speed.Pause)
            {
                jogHeld = false;
                jogSource = JogSource.None;
                jogStopAbs = -1;
            }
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
            dayStepLeft = PlayStepSeconds;
            // One game hour at 1000x without touching the speed the player last chose.
            CurrentSpeed = Speed.Fastest;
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
            if (runSinceSpend >= PlayStepSeconds)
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
            Time.timeScale = Mathf.Min(MultiplierFor(CurrentSpeed), VisualTimeScaleCap);
            appliedScale = true;
        }

        /// <summary>Called when a shift ends (the week bar completed): time moved, so the play budget refills.</summary>
        public void NotifyManualEndWeek()
        {
            plays.Refill();
            dayStepPending = false;
            weekAccum = 0.0;
            WeekProgress01 = 0f;
        }

        /// <summary>Survey paint overage — advance colony clock by whole or fractional days (may trigger End Week).</summary>
        public void AdvanceColonyDays(float days, int maxEndWeeksThisCall = 24)
        {
            if (runEnded || !MainGameController.IsActive || days <= 0.0001f) return;
            AdvanceGameSeconds(SecondsPerDay * (double)days);
            GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
        }

        // ── Card timeline jump (forward-only, chunked) ──────────────────────
        /// <summary>Max work-calendar hours advanced in one frame during a timeline jump (RTS chunking).</summary>
        public const int JumpMaxHoursPerFrame = 6;
        /// <summary>Wall-ms budget for one jump frame before deferring the rest.</summary>
        public const double JumpMaxMsPerFrame = 2.0;

        double jumpTargetAbs = -1;
        bool jumpActive;

        public bool JumpActive => jumpActive;
        public double JumpTargetAbsolute => jumpTargetAbs;

        public double AbsoluteGameSeconds
        {
            get
            {
                int week = MainGameController.Instance?.Colony?.Week ?? 0;
                return week * (double)SecondsPerWeekNormal + weekAccum;
            }
        }

        /// <summary>
        /// Forward-only jump to an absolute colony time (from a card timeline mark). Chunks across frames;
        /// never rewinds. Lands paused. Returns false if refused (past target, briefing, ended, …).
        /// </summary>
        public bool TryBeginJumpTo(double absoluteSeconds)
        {
            if (runEnded || !MainGameController.IsActive) return false;
            if (briefingHold && BriefingStillVisible()) return false;
            if (GameDevTV.RTS.UI.PauseMenuUI.IsOpen || GameDevTV.RTS.UI.MainMenuUI.IsOpen) return false;
            double now = AbsoluteGameSeconds;
            if (absoluteSeconds <= now + 0.5) return false;
            jumpTargetAbs = absoluteSeconds;
            jumpActive = true;
            // Hold visuals paused while the sim catches up in chunks.
            CurrentSpeed = Speed.Pause;
            ApplyTimeScale();
            GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
            return true;
        }

        public void CancelJump()
        {
            jumpActive = false;
            jumpTargetAbs = -1;
        }

        /// <summary>
        /// Playhead jumps skip wall-clock frames, so walks and on-foot surveys must be advanced
        /// explicitly for each work-hour chunk (builders otherwise stay "Crew en route" forever).
        /// Cable jobs tick through <see cref="MainGameConstruction.TickAllFromTimeLapse"/>.
        /// </summary>
        public static void AdvanceWorkDuringJump(float step, MainGameSurveyMission survey, MainGameColony colony)
        {
            if (step <= 0f) return;
            if (survey != null && survey.IsSearching)
                survey.AdvanceClock(step);
            colony?.AdvanceBuilderWalk(step);
        }

        void TickJumpCatchUp()
        {
            if (!jumpActive || runEnded) return;
            if (briefingHold)
            {
                // A report opened mid-jump: stop and leave the hold in charge.
                jumpActive = false;
                jumpTargetAbs = -1;
                return;
            }

            var sw = Stopwatch.StartNew();
            int hours = 0;
            var survey = MainGameSurveyMission.Instance;
            while (jumpActive && hours < JumpMaxHoursPerFrame && sw.Elapsed.TotalMilliseconds < JumpMaxMsPerFrame)
            {
                double now = AbsoluteGameSeconds;
                if (now >= jumpTargetAbs - 0.25)
                {
                    FinishJump();
                    return;
                }

                float hourBefore = HourOfDay;
                bool workHour = MainGameWorkday.IsWorkHour(hourBefore);
                double nextHour = (System.Math.Floor(weekAccum / SecondsPerHour + 1e-9) + 1.0) * SecondsPerHour;
                double step = System.Math.Min(nextHour - weekAccum, jumpTargetAbs - now);
                if (step < 1e-6) step = System.Math.Min(SecondsPerHour, jumpTargetAbs - now);
                if (step <= 0) { FinishJump(); return; }

                AdvanceGameSeconds(step);
                if (workHour)
                    AdvanceWorkDuringJump((float)step, survey, MainGameController.Instance?.Colony);

                hours++;
                MainGameConstruction.RequestTimeLapseTick();
                MainGameConstruction.TickAllFromTimeLapse();

                if (briefingHold || runEnded)
                {
                    jumpActive = false;
                    jumpTargetAbs = -1;
                    return;
                }
            }

            if (AbsoluteGameSeconds >= jumpTargetAbs - 0.25)
                FinishJump();
        }

        void FinishJump()
        {
            jumpActive = false;
            jumpTargetAbs = -1;
            CurrentSpeed = Speed.Pause;
            ApplyTimeScale();
            plays.Refill();
            GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
            var colony = MainGameController.Instance?.Colony;
            if (colony != null)
                GameDevTV.RTS.UI.MainGameHUD.Instance?.Refresh(colony);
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
                Speed.Pause => "PAUSED (hold the bottom timeline or Space to run time at the HOLD SPEED)",
                Speed.Slow => "JOG 1x",
                Speed.Normal => "JOG 1x",
                Speed.Fast => "JOG 10x",
                Speed.Faster => "JOG 100x",
                Speed.Fastest => "JOG 1000x",
                Speed.Warp => "JOG 10,000x",
                Speed.Hyper => "JOG 100,000x",
                _ => "JOG 1x"
            };
        }
    }
}
