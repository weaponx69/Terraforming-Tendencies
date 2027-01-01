using System;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-412 (Brian 2026-12-30): Intuitive, zero-reading four-beat Prologue onboarding flow.
    /// Teaches the core loop by doing — one glowing control at a time paired with short spoken Mission Control comms:
    ///   Beat 1 · Colony basics (Survey Team -> Ice Drill -> Power)
    ///   Beat 2 · Globe & scanning (OPEN GLOBE -> ? pin -> SCAN)
    ///   Beat 3 · Planetary Projects (PROJECTS -> Graphene disk loft, including Research -> Graphene Aerosols if locked)
    ///   Beat 4 · Passing time (ADVANCE TIME on the Globe to watch years move and experience auto-pause)
    /// Presentation & guidance only: never alters balance, costs, research locks, or deadlines.
    /// Backward-compatible with existing saves: mid/late-game saves seed completed beats on load.
    /// </summary>
    [Flags]
    public enum PrologueGuideBeats
    {
        None = 0,
        ColonyBasics = 1 << 0,
        GlobeScan = 1 << 1,
        PlanetaryProjects = 1 << 2,
        AdvanceTime = 1 << 3,
        All = ColonyBasics | GlobeScan | PlanetaryProjects | AdvanceTime
    }

    public sealed partial class MainGameColony
    {
        public int PrologueGuideBeatsDone { get; private set; }
        public int PrologueGuideSpokenMask { get; private set; }
        bool prologueAdvanceTimeStarted;
        int prologueAdvanceStartWeek;

        const int SpokenBeat1 = 1 << 0;
        const int SpokenBeat1Build = 1 << 1;
        const int SpokenBeat2 = 1 << 2;
        const int SpokenBeat3Research = 1 << 3;
        const int SpokenBeat3 = 1 << 4;
        const int SpokenBeat4 = 1 << 5;
        const int SpokenComplete = 1 << 6;

        public bool IsPrologueBeatDone(PrologueGuideBeats beat) =>
            (PrologueGuideBeatsDone & (int)beat) == (int)beat;

        public void MarkPrologueBeatDone(PrologueGuideBeats beat)
        {
            PrologueGuideBeatsDone |= (int)beat;
        }

        /// <summary>True right after Graphene disk loft is queued/started and the player hasn't yet run Advance Time.</summary>
        public bool WantsPrologueBeat4AdvanceTime =>
            TerraformChapterActive && !ContractCancelled
            && !IsPrologueBeatDone(PrologueGuideBeats.AdvanceTime)
            && (IsPrologueBeatDone(PrologueGuideBeats.PlanetaryProjects)
                || Built(MainGamePlanetProject.NanorodLoft) + Queued(MainGamePlanetProject.NanorodLoft) > 0);

        public void OnPrologueGlobeScanStarted()
        {
            MarkPrologueBeatDone(PrologueGuideBeats.GlobeScan);
        }

        public void OnPrologueProjectStarted(MainGamePlanetProject proj)
        {
            if (proj == MainGamePlanetProject.NanorodLoft)
            {
                MarkPrologueBeatDone(PrologueGuideBeats.ColonyBasics | PrologueGuideBeats.GlobeScan | PrologueGuideBeats.PlanetaryProjects);
                SpeakPrologueOnce(SpokenBeat4, "prologue-beat4",
                    "Loft underway. Hit Advance Time on the Globe to pass years. It pauses automatically when something needs you.");
            }
        }

        public void OnPrologueAdvanceTimePressed()
        {
            if (!WantsPrologueBeat4AdvanceTime) return;
            prologueAdvanceTimeStarted = true;
            prologueAdvanceStartWeek = Week;
        }

        public void OnPrologueGeoscapeTickOrAutoPause(bool autoPaused)
        {
            if (!prologueAdvanceTimeStarted || IsPrologueBeatDone(PrologueGuideBeats.AdvanceTime)) return;
            if (autoPaused || Week - prologueAdvanceStartWeek >= 30)
            {
                prologueAdvanceTimeStarted = false;
                MarkPrologueBeatDone(PrologueGuideBeats.All);
                SpeakPrologueOnce(SpokenComplete, "prologue-complete",
                    "Time is moving and auto-pause is armed. Mars is yours, Commander.");
            }
        }

        /// <summary>Called from the spotlight controller to trigger short spoken Mission Control cues once per beat.</summary>
        public void TickPrologueOnboardingComms(bool globeOpen)
        {
            if (ContractCancelled) return;
            if (!TerraformChapterActive && MainGameStep < MainGameData.MainGameSteps)
            {
                if (MainGameStep == 0)
                {
                    if (!globeOpen)
                        SpeakPrologueOnce(SpokenBeat1, "prologue-beat1",
                            "Welcome to Mars, Commander. Open the Globe and scan a glowing question mark for water ice.");
                    else
                        SpeakPrologueOnce(SpokenBeat2, "prologue-beat2",
                            "You are on the Mars Globe. Click a glowing question mark, then press Scan.");
                }
                else if (MainGameStep == 1 && !globeOpen)
                {
                    SpeakPrologueOnce(SpokenBeat1Build, "prologue-beat1-build",
                        "Water ice located. Build an Ice Drill on a lit pad, then connect power.");
                }
                else if (MainGameStep >= 2 && AnyPoweredOxygen() && CountFinished(MainGameBuildingId.Aquifer) > 0)
                {
                    MarkPrologueBeatDone(PrologueGuideBeats.ColonyBasics);
                }
                return;
            }

            if (!TerraformChapterActive || IsPrologueBeatDone(PrologueGuideBeats.All)) return;

            MarkPrologueBeatDone(PrologueGuideBeats.ColonyBasics | PrologueGuideBeats.GlobeScan);

            if (Built(MainGamePlanetProject.NanorodLoft) + Queued(MainGamePlanetProject.NanorodLoft) > 0)
            {
                MarkPrologueBeatDone(PrologueGuideBeats.PlanetaryProjects);
                if (!IsPrologueBeatDone(PrologueGuideBeats.AdvanceTime))
                {
                    SpeakPrologueOnce(SpokenBeat4, "prologue-beat4",
                        "Loft underway. Hit Advance Time on the Globe to pass years. It pauses automatically when something needs you.");
                }
                return;
            }

            bool nanoUnlocked = Research != null && Research.IsUnlocked(MainGameResearchId.NanorodAerosols);
            if (!nanoUnlocked)
            {
                if (ScienceLabCount > 0 && Research != null && Research.Active == MainGameResearchId.None)
                {
                    SpeakPrologueOnce(SpokenBeat3Research, "prologue-beat3-research",
                        "Open Research and start Graphene Aerosols to unlock your first planetary project.");
                }
            }
            else if (string.IsNullOrEmpty(WhyCannotStartProject(MainGamePlanetProject.NanorodLoft)))
            {
                SpeakPrologueOnce(SpokenBeat3, "prologue-beat3",
                    "Open Projects on the Globe and start the Graphene disk loft to begin warming Mars.");
            }
        }

        void SpeakPrologueOnce(int bit, string key, string text)
        {
            if ((PrologueGuideSpokenMask & bit) != 0) return;
            PrologueGuideSpokenMask |= bit;
            MainGameRadioChatter.OnPrologueBeat(key, text);
        }

        void CapturePrologueGuide(MainGameColonySnapshot s)
        {
            s.prologueGuideBeatsDone = PrologueGuideBeatsDone;
            s.prologueGuideSpoken = PrologueGuideSpokenMask;
        }

        void RestorePrologueGuide(MainGameColonySnapshot s)
        {
            prologueAdvanceTimeStarted = false;
            if (s.prologueGuideBeatsDone != 0 || s.prologueGuideSpoken != 0)
            {
                PrologueGuideBeatsDone = s.prologueGuideBeatsDone;
                PrologueGuideSpokenMask = s.prologueGuideSpoken;
                return;
            }

            // Backward-compatible seeding for older saves so mid/late-game players never get Prologue prompts.
            if (CurrentEra > MarsEra.FrontierLanding
                || Built(MainGamePlanetProject.NanorodLoft) > 0
                || PlanetTemperature > -55f)
            {
                PrologueGuideBeatsDone = (int)PrologueGuideBeats.All;
                PrologueGuideSpokenMask = SpokenBeat1 | SpokenBeat1Build | SpokenBeat2 | SpokenBeat3Research | SpokenBeat3 | SpokenBeat4 | SpokenComplete;
            }
            else if (TerraformChapterActive)
            {
                int done = (int)(PrologueGuideBeats.ColonyBasics | PrologueGuideBeats.GlobeScan);
                int spoken = SpokenBeat1 | SpokenBeat1Build | SpokenBeat2;
                if (Queued(MainGamePlanetProject.NanorodLoft) > 0)
                {
                    done |= (int)PrologueGuideBeats.PlanetaryProjects;
                    spoken |= SpokenBeat3Research | SpokenBeat3;
                }
                PrologueGuideBeatsDone = done;
                PrologueGuideSpokenMask = spoken;
            }
            else
            {
                int done = 0;
                int spoken = 0;
                if (MainGameStep >= 1) { done |= (int)PrologueGuideBeats.GlobeScan; spoken |= SpokenBeat1 | SpokenBeat2; }
                if (MainGameStep >= 2 && AnyPoweredOxygen() && CountFinished(MainGameBuildingId.Aquifer) > 0)
                {
                    done |= (int)PrologueGuideBeats.ColonyBasics;
                    spoken |= SpokenBeat1Build;
                }
                PrologueGuideBeatsDone = done;
                PrologueGuideSpokenMask = spoken;
            }
        }
    }
}

