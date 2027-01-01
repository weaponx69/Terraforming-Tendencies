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
    /// Default: <b>running at 1x</b> (Brian t479u/t481u, 2026-12-11: the game just runs; nothing starts paused). Held Space runs time at the selected
    /// HOLD SPEED (Brian t692u, 2026-12-16), a manual pause stays until the player resumes, and modals (briefings, Upgrade, planet map, pause menu)
    /// hold the clock and give it back at the speed it had (1x unless the player had paused it).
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

        /// <summary>The speed a run starts at and returns to when nothing is holding the clock (Brian t481u).</summary>
        public const Speed DefaultSpeed = Speed.Normal;

        public Speed CurrentSpeed { get; private set; } = DefaultSpeed;

        /// <summary>Ages I-V (outside the Prologue): the local Colony view runs at 1x real time with a simple Pause / 1x bar;
        /// fast-forwarding days and weeks happens on the 3D Mars Globe (HGW-403).</summary>
        public static bool IsGeoscapeBuildModePaused
        {
            get
            {
                var c = MainGameController.Instance?.Colony;
                return MainGamePrologueGlobe.GlobeLoopActive(c);
            }
        }
        /// <summary>True when the player paused on purpose (Space, II, the report's Pause). Modals never set it, so they resume 1x.</summary>
        public bool ManuallyPaused => manualPaused;
        public float WeekProgress01 { get; private set; }

        Speed speedBeforePause = Speed.Normal;
        Speed speedBeforeBriefing = Speed.Pause;
        bool manualPaused;
        /// <summary>A 10x/100x/1000x hold started from a manual pause: letting go goes back to the pause.</summary>
        bool returnToPauseAfterJog;
        Speed speedBeforeOverlay = DefaultSpeed;
        bool mainMenuFrozen;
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
                // kW grid: the ship battery drains / recharges continuously with the colony clock.
                MainGameController.Instance?.Colony?.AdvancePowerHours(step / SecondsPerHour);
                MainGameController.Instance?.Colony?.AdvanceDecisionWindowHours(step / SecondsPerHour);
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

        /// <summary>HGW-423: short label describing any external system currently holding pause, or "" if player-controlled.</summary>
        public string PauseHoldReason()
        {
            if (runEnded) return "run ended";
            if (GameDevTV.RTS.UI.PauseMenuUI.IsOpen) return "menu open";
            if (GameDevTV.RTS.UI.MainGameDecisionWindowUI.IsOpen) return "decision waiting";
            if (briefingHold && BriefingStillVisible()) return "briefing open";
            if (GameDevTV.RTS.UI.MainGamePlanetMapUI.IsShowing) return "globe open";
            return "";
        }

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
                    // A report that opens mid-hold (timeline bar, Space/1-4 jog) must not bring the jog speed back when it
                    // closes: nobody is holding any more, so it resumes at 1x (blind playtest 2026-12-15: clock stuck at JOG 10,000x).
                    speedBeforeBriefing = jogHeld ? DefaultSpeed : CurrentSpeed;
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
                manualPaused = true;
                CurrentSpeed = Speed.Pause;
                ApplyTimeScale();
                GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
                return;
            }
            stayPausedAfterBriefing = false;
            runWhenHoldReleases = false;
            // Back to what the player had: a manual pause stays paused, anything else runs (1x unless a faster speed was set).
            SetSpeed(manualPaused ? Speed.Pause : RunnableSpeedBeforeHold());
        }

        /// <summary>The running speed a released hold goes back to. A jog hold (10x+ while a button was held) goes back to 1x.</summary>
        Speed RunnableSpeedBeforeHold()
        {
            Speed s = speedBeforeBriefing != Speed.Pause ? speedBeforeBriefing
                : speedBeforePause != Speed.Pause ? speedBeforePause : DefaultSpeed;
            return s == Speed.Slow ? Speed.Normal : s;
        }

        /// <summary>Close the Upgrade screen and stay paused (legacy). A manual pause from now on, so nothing resumes it.</summary>
        public void ReleaseBriefingHoldStayPaused()
        {
            if (runEnded) return;
            runWhenHoldReleases = false;
            manualPaused = true;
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
            manualPaused = true;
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
            manualPaused = false;
            SetSpeed(RunnableSpeedBeforeHold());
        }

        /// <summary>The report's Pause button while an Upgrade screen is still waiting: remember it as a manual pause.</summary>
        public void MarkPauseChoice()
        {
            if (!runEnded) manualPaused = true;
        }

        /// <summary>Remember Next shift if an Upgrade screen takes over the hold after the report closes.</summary>
        public void ArmRunWhenHoldReleases()
        {
            runWhenHoldReleases = !runEnded;
            if (!runEnded) manualPaused = false;
        }

        /// <summary>Upgrade Done: Next shift runs; otherwise the clock goes back to what the player had (1x, or paused if they paused it).</summary>
        public void ReleaseBriefingHoldHonoringChoice()
        {
            if (runWhenHoldReleases) ReleaseBriefingHoldAndRun();
            else ReleaseBriefingHold(); // resumes at the speed the player had; a manual pause (the report's Pause) stays paused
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
            // Keep Playing: the colony carries on at 1x (Brian t481u: no paused starts).
            manualPaused = false;
            CurrentSpeed = DefaultSpeed;
            ApplyTimeScale();
            GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
        }

        /// <summary>Save (PK item 16): how far into the current shift the clock is.</summary>
        internal float SavedWeekAccum => (float)weekAccum;

        /// <summary>Load (PK item 16): same plays and shift progress, clock running at 1x (Brian t481u), no briefing hold.</summary>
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
            manualPaused = ended;
            returnToPauseAfterJog = false;
            CurrentSpeed = ended ? Speed.Pause : DefaultSpeed;
            speedBeforePause = Speed.Normal;
            speedBeforeBriefing = Speed.Pause;
            ApplyTimeScale();
            GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
        }

        /// <summary>HGW-372: daylight window for a Continue load-in (local Mars hours).</summary>
        public const float LoadInDaylightFromHour = 7f;
        public const float LoadInDaylightUntilHour = 17.5f;
        public const float LoadInMorningHour = 9.5f;

        /// <summary>
        /// HGW-372: if the restored clock is before 07:00 or at/after 17:30, set it to 09:30 of the same colony day.
        /// Only the hour within the day changes; the day of the week, week, date and year stay as saved.
        /// </summary>
        internal bool MoveLoadedNightToMorning()
        {
            float hour = HourOfDay;
            if (hour >= LoadInDaylightFromHour && hour < LoadInDaylightUntilHour) return false;
            double dayStart = System.Math.Floor(weekAccum / SecondsPerDay) * SecondsPerDay;
            weekAccum = dayStart + LoadInMorningHour * SecondsPerHour;
            WeekProgress01 = Mathf.Clamp01((float)(weekAccum / SecondsPerWeekNormal));
            Debug.Log($"[MainGameTimeLapse] Continue loaded at {hour:0.00} h (night); clock set to {LoadInMorningHour:0.0} h of the same colony day.");
            return true;
        }

        /// <summary>New run in the same Play session: clear the ended-run lock.</summary>
        public void ResetForNewRun()
        {
            runEnded = false;
            briefingHold = false;
            ResetPlayBudget();
            weekAccum = NewRunStartSeconds;
            WeekProgress01 = 0f;
            manualPaused = false;
            returnToPauseAfterJog = false;
            CurrentSpeed = DefaultSpeed;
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
            CurrentSpeed = DefaultSpeed;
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

            // The title menu sits over the game scene: the colony clock waits for LAND / Continue.
            if (GameDevTV.RTS.UI.MainMenuUI.IsOpen)
            {
                mainMenuFrozen = true;
                GameDelta = 0f;
                if (Time.timeScale != 0f) Time.timeScale = 0f;
                return;
            }
            if (mainMenuFrozen)
            {
                mainMenuFrozen = false;
                ApplyTimeScale();
            }

            // HGW-403 (Brian t2052u: "Don't pause it. Keep the timeline running."): Ages I-V local Colony view runs
            // at regular 1x real time alongside the 3D Mars Globe timeline. Fast-forward lives on the Globe, so the
            // colony clock only ever sits at Pause or 1x here.
            if (globeRun)
            {
                if (!MainGamePrologueGlobe.GlobeOpen || runEnded || briefingHold)
                {
                    globeRun = false;
                    if (!runEnded && !briefingHold) { CurrentSpeed = manualPaused ? Speed.Pause : DefaultSpeed; ApplyTimeScale(); }
                }
                else if (GameDevTV.RTS.UI.PauseMenuUI.IsOpen || GameDevTV.RTS.UI.MainMenuUI.IsOpen
                    || GameDevTV.RTS.UI.MainGameDecisionWindowUI.IsOpen)
                    StopGlobeRun();
            }
            if (IsGeoscapeBuildModePaused && !globeRun && !jogHeld && !dayStepActive && !jumpActive
                && CurrentSpeed != Speed.Pause && MultiplierFor(CurrentSpeed) > 1f)
            {
                CurrentSpeed = Speed.Normal;
                ApplyTimeScale();
                GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
            }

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
            float realCap = (jogStopAbs >= 0 || globeRun) && mult > 1000f ? 0.25f : 0.1f;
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
                BeginJog(speed, fromPointer: true, holdOnly: true);
            if (!jogHeld) return false;
            jogStopAbs = absoluteTarget;
            return true;
        }

        /// <summary>Hold-to-run jog shuttle (HUD speed buttons + Space / 1–4). Release pauses.</summary>
        public bool JogActive => jogHeld;

        /// <summary>Start advancing at <paramref name="speed"/> while the control is held.</summary>
        public void BeginJog(Speed speed, bool fromPointer = false, bool holdOnly = false)
        {
            if (runEnded || speed == Speed.Pause)
            {
                EndJog();
                return;
            }
            if (briefingHold && BriefingStillVisible()) return;
            if (GameDevTV.RTS.UI.PauseMenuUI.IsOpen || GameDevTV.RTS.UI.MainMenuUI.IsOpen) return;
            // 1x just resumes. A faster hold from a manual pause goes back to the pause when released; otherwise it returns to 1x.
            if (!jogHeld) returnToPauseAfterJog = manualPaused && (holdOnly || speed != Speed.Normal);
            jogHeld = true;
            jogStopAbs = -1; // BeginJogTo sets its stop after this
            jogSource = fromPointer ? JogSource.Pointer : JogSource.Keyboard;
            SetSpeed(speed);
        }

        bool OverlayHoldsClock => briefingHold || GameDevTV.RTS.UI.PauseMenuUI.IsOpen || GameDevTV.RTS.UI.MainMenuUI.IsOpen;

        /// <summary>Release the jog shuttle: the clock goes back to 1x (or to the manual pause it was held from). A modal keeps it stopped.</summary>
        public void EndJog()
        {
            jogSource = JogSource.None;
            jogStopAbs = -1;
            bool wasJog = jogHeld;
            jogHeld = false;
            if (runEnded) return;
            if (!wasJog && IsPaused)
            {
                GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
                return;
            }
            if (OverlayHoldsClock)
            {
                // A report or menu took over mid-hold: stop without calling it a manual pause; its release restores the speed.
                if (!IsPaused) { CurrentSpeed = Speed.Pause; ApplyTimeScale(); }
                GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
                return;
            }
            bool back = returnToPauseAfterJog;
            returnToPauseAfterJog = false;
            SetSpeed(back ? Speed.Pause : DefaultSpeed);
        }

        bool globeRun;
        /// <summary>HGW-408: the Prologue Globe is running the colony clock.</summary>
        public bool GlobeRunning => globeRun;

        public void StartGlobeRun(Speed speed)
        {
            if (runEnded || !MainGamePrologueGlobe.GlobeOpen) return;
            briefingHold = false;
            stayPausedAfterBriefing = false;
            jogHeld = false;
            jogSource = JogSource.None;
            jogStopAbs = -1;
            globeRun = true;
            CurrentSpeed = speed;
            ApplyTimeScale();
        }

        public void StopGlobeRun()
        {
            globeRun = false;
            if (runEnded) return;
            CurrentSpeed = Speed.Pause;
            ApplyTimeScale();
        }

        /// <summary>Leaving the Prologue Globe: back to 1x, or still paused if the player had paused the camp.</summary>
        public void ReleaseGlobe()
        {
            globeRun = false;
            if (runEnded) return;
            if (briefingHold && BriefingStillVisible()) { speedBeforeBriefing = DefaultSpeed; return; }
            briefingHold = false;
            stayPausedAfterBriefing = false;
            SetSpeed(manualPaused ? Speed.Pause : DefaultSpeed);
        }

        void HandleJogInput()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (MainGamePrologueGlobe.Active)
            {
                // HGW-408: Prologue camp is Pause / 1x; fast-forward lives on the Globe.
                if (jogHeld) EndJog();
                if (MainGamePrologueGlobe.GlobeOpen || (briefingHold && BriefingStillVisible())
                    || GameDevTV.RTS.UI.PauseMenuUI.IsOpen || GameDevTV.RTS.UI.MainMenuUI.IsOpen) return;
                var sel = UnityEngine.EventSystems.EventSystem.current;
                if (sel != null && sel.currentSelectedGameObject != null
                    && sel.currentSelectedGameObject.GetComponent<TMPro.TMP_InputField>() != null) return;
                if (kb.digit0Key.wasPressedThisFrame || kb.numpad0Key.wasPressedThisFrame) ManualPause();
                else if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) SetSpeed(Speed.Normal);
                else if (kb.spaceKey.wasPressedThisFrame && !MainGameMilestoneCutsceneUI.IsOpen && !GameDevTV.RTS.UI.MainGameDecisionWindowUI.IsOpen) TogglePause();
                return;
            }
            if (briefingHold || GameDevTV.RTS.UI.PauseMenuUI.IsOpen || GameDevTV.RTS.UI.MainMenuUI.IsOpen)
            {
                if (jogHeld) EndJog();
                return;
            }

            // HGW-364: Don't steal number keys while typing in an input field.
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es != null && es.currentSelectedGameObject != null
                && es.currentSelectedGameObject.GetComponent<TMPro.TMP_InputField>() != null)
            {
                if (jogSource == JogSource.Keyboard) EndJog();
                return;
            }

            // HGW-364: Direct speed hotkeys 1-4 (tap or hold sets persistent speed so fast-forward works reliably);
            // 0 pauses; held Space still runs at the timeline's selected HOLD SPEED.
            if (kb.digit4Key.wasPressedThisFrame || kb.numpad4Key.wasPressedThisFrame) { jogHeld = false; jogSource = JogSource.None; SetSpeed(Speed.Fastest); return; }
            if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) { jogHeld = false; jogSource = JogSource.None; SetSpeed(Speed.Faster); return; }
            if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) { jogHeld = false; jogSource = JogSource.None; SetSpeed(Speed.Fast); return; }
            if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) { jogHeld = false; jogSource = JogSource.None; SetSpeed(Speed.Normal); return; }
            if (kb.digit0Key.wasPressedThisFrame || kb.numpad0Key.wasPressedThisFrame) { ManualPause(); return; }

            Speed? keySpeed = null;
            bool spaceHold = false;
            if (kb.digit4Key.isPressed || kb.numpad4Key.isPressed) { if (CurrentSpeed != Speed.Fastest) SetSpeed(Speed.Fastest); return; }
            if (kb.digit3Key.isPressed || kb.numpad3Key.isPressed) { if (CurrentSpeed != Speed.Faster) SetSpeed(Speed.Faster); return; }
            if (kb.digit2Key.isPressed || kb.numpad2Key.isPressed) { if (CurrentSpeed != Speed.Fast) SetSpeed(Speed.Fast); return; }
            if (kb.digit1Key.isPressed || kb.numpad1Key.isPressed) { if (CurrentSpeed != Speed.Normal) SetSpeed(Speed.Normal); return; }
            if (kb.spaceKey.isPressed)
            {
                // Brian t691u/t692u (2026-12-16: "The spacebar was supposed to make time pass at the selected time."):
                // held Space runs time at the HOLD SPEED picked on the bottom timeline again (t411u).
                keySpeed = GameDevTV.RTS.UI.MainGameTimelineUI.RunSpeed;
                spaceHold = true;
            }

            if (keySpeed != null)
            {
                if (jogSource != JogSource.Pointer && (!jogHeld || CurrentSpeed != keySpeed.Value))
                    BeginJog(keySpeed.Value, fromPointer: false, holdOnly: spaceHold);
            }
            else if (jogSource == JogSource.Keyboard)
                EndJog();
        }

        /// <summary>Space: pause when running, back to 1x when paused (Brian t481u). Does nothing while a report or menu owns the clock.</summary>
        public void TogglePause()
        {
            if (runEnded) return;
            if (briefingHold && BriefingStillVisible()) return;
            if (GameDevTV.RTS.UI.PauseMenuUI.IsOpen || GameDevTV.RTS.UI.MainMenuUI.IsOpen) return;
            if (IsPaused && !jogHeld)
            {
                SetSpeed(DefaultSpeed);
                return;
            }
            ManualPause();
        }

        /// <summary>The player pauses on purpose (II button, Space). It stays paused through reports and menus until they resume.</summary>
        public void ManualPause()
        {
            if (runEnded) return;
            if (briefingHold && BriefingStillVisible()) return;
            returnToPauseAfterJog = false;
            SetSpeed(Speed.Pause);
        }

        /// <summary>A menu (Esc pause menu) stops the clock without it counting as a manual pause.</summary>
        public void PauseForOverlay()
        {
            if (runEnded) return;
            if (dayStepActive)
            {
                // The day step was cut short: same as before, the budget refills and the clock stays paused.
                dayStepActive = false;
                plays.Refill();
                manualPaused = true;
            }
            else if (!IsPaused)
            {
                if (jogHeld && returnToPauseAfterJog) manualPaused = true;
                speedBeforeOverlay = jogHeld || CurrentSpeed == Speed.Slow ? DefaultSpeed : CurrentSpeed;
            }
            jogHeld = false;
            jogSource = JogSource.None;
            jogStopAbs = -1;
            returnToPauseAfterJog = false;
            CurrentSpeed = Speed.Pause;
            ApplyTimeScale();
            GameDevTV.RTS.UI.MainGameHUD.Instance?.RefreshTimeControls();
        }

        /// <summary>The menu closed: back to the speed the clock had, or still paused if the player had paused it.</summary>
        public void ResumeAfterOverlay()
        {
            if (runEnded || briefingHold) return;
            Speed back = speedBeforeOverlay != Speed.Pause ? speedBeforeOverlay : DefaultSpeed;
            SetSpeed(manualPaused ? Speed.Pause : back);
        }

        public void SetSpeed(Speed speed)
        {
            if (runEnded) return;
            if (globeRun) globeRun = false;
            // HGW-403: Ages I-V colony clock is Pause / 1x only; faster speeds belong to the 3D Mars Globe.
            if (IsGeoscapeBuildModePaused && speed != Speed.Pause && MultiplierFor(speed) > 1f)
                speed = Speed.Normal;
            if (dayStepActive)
            {
                // The player took the clock back (Space / speed button) before the day finished.
                dayStepActive = false;
                plays.Refill();
            }
            dayStepPending = false;
            manualPaused = speed == Speed.Pause;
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
            if (runEnded || !IsPaused || IsGeoscapeBuildModePaused) return;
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
                    manualPaused = true; // a paused play step: the clock waits for the player again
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
            manualPaused = true;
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
            if (colony != null && colony.AdvanceCableJob(step)) MainGameController.Instance?.StoryCheckAndAnnounce();
            colony?.AdvanceSupplyPod(step); // PK item 49: crates keep coming in through a time jump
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
            manualPaused = true;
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
                Speed.Pause => MainGamePrologueGlobe.Active || GameDevTV.RTS.UI.MainGamePlanetMapUI.CleanGlobe ? "PAUSED" : "PAUSED (hold Space or the timeline, or click 1x)",
                Speed.Slow => "1x",
                Speed.Normal => "1x",
                Speed.Fast => "JOG 10x",
                Speed.Faster => "JOG 100x",
                Speed.Fastest => "JOG 1000x",
                Speed.Warp => "JOG 10,000x",
                Speed.Hyper => "JOG 100,000x",
                _ => "JOG 1x"
            };
        }

#if UNITY_EDITOR
        /// <summary>Playtest bot: advance the colony clock (timeline model — no End Week button).</summary>
        public void PlaytestAdvanceColonyTime(double seconds)
        {
            if (seconds < SecondsPerHour) seconds = SecondsPerHour;
            if (IsPaused && !briefingHold) SetSpeed(DefaultSpeed);

            // Pipeline /api/exec has a ~5s main-thread cap — spread sim work across harness polls.
            const int maxHoursPerEval = 6;
            const int maxMsPerEval = 100;
            var survey = MainGameSurveyMission.Instance;
            var colony = MainGameController.Instance?.Colony;
            double end = AbsoluteGameSeconds + seconds;
            int hours = 0;
            var sw = Stopwatch.StartNew();
            while (AbsoluteGameSeconds < end - 1e-6 && hours < maxHoursPerEval && sw.ElapsedMilliseconds < maxMsPerEval)
            {
                if (briefingHold || runEnded) break;
                float hourBefore = HourOfDay;
                bool workHour = MainGameWorkday.IsWorkHour(hourBefore);
                double nextHour = (System.Math.Floor(weekAccum / SecondsPerHour + 1e-9) + 1.0) * SecondsPerHour;
                double step = System.Math.Min(nextHour - weekAccum, end - AbsoluteGameSeconds);
                if (step < 1e-6) step = System.Math.Min(SecondsPerHour, end - AbsoluteGameSeconds);
                if (step <= 0) break;
                AdvanceGameSeconds(step);
                if (workHour)
                    AdvanceWorkDuringJump((float)step, survey, colony);
                MainGameConstruction.RequestTimeLapseTick();
                MainGameConstruction.TickAllFromTimeLapse();
                hours++;
            }
        }
#endif
    }
}
