#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Prologue UI playthrough (xdotool + <see cref="MainGameUiPlaythrough"/>), then terraform chapter
    /// (<see cref="MainGameChapterBot"/> button invokes). One <see cref="StepJson"/> poll API for
    /// tools/main-game-full-playthrough.sh.
    /// </summary>
    public static class MainGameFullPlaythrough
    {
        public const int MaxTerraformTicks = 8000;

        public static bool ThroughLivingPlanet { get; set; } = true;

        enum Phase { Prologue, Handoff, Terraform, Won }

        static Phase phase = Phase.Prologue;
        static int terraformTicks;
        static int handoffStuck;
        static readonly List<string> gapLog = new();

        public static void ResetSession()
        {
            phase = Phase.Prologue;
            terraformTicks = 0;
            handoffStuck = 0;
            gapLog.Clear();
            MainGameUiPlaythrough.ResetSession();
            MainGameChapterBot.Reset();
        }

        public static string GapLogText()
        {
            if (gapLog.Count == 0) return "";
            var sb = new StringBuilder();
            foreach (var line in gapLog) sb.AppendLine(line);
            return sb.ToString();
        }

        static void NoteGap(string line)
        {
            if (gapLog.Count > 0 && gapLog[gapLog.Count - 1] == line) return;
            gapLog.Add(line);
            Debug.LogWarning("[MainGameFullPlaythrough] GAP " + line);
        }

        public static string StepJson()
        {
            if (!ThroughLivingPlanet)
                return MainGameUiPlaythrough.StepJson();

            if (terraformTicks >= MaxTerraformTicks && phase == Phase.Terraform)
                return ChapterJson("error", "terraform_cap", 0, 2000,
                    $"terraform tick cap {MaxTerraformTicks} shifts={MainGameChapterBot.Shifts}");

            switch (phase)
            {
                case Phase.Prologue:
                {
                    var colony = MainGameController.Instance?.Colony;
                    string prologue = MainGameUiPlaythrough.StepJson();
                    if (colony != null && colony.MainGameStep >= MainGameData.MainGameSteps)
                    {
                        phase = Phase.Handoff;
                        handoffStuck = 0;
                        MainGameChapterBot.Reset();
                        return ChapterJson("wait", "prologue_done_handoff", 0, 600,
                            "prologue steps complete — clicking Keep Playing via chapter bot");
                    }
                    if (prologue.Contains("\"status\":\"done\""))
                    {
                        if (prologue.Contains("\"phase\":\"cancelled\"")) return prologue;
                        phase = Phase.Handoff;
                        handoffStuck = 0;
                        MainGameChapterBot.Reset();
                        return ChapterJson("wait", "prologue_done_handoff", 0, 600,
                            "prologue UI done — handoff to terraform chapter");
                    }
                    return prologue;
                }
                case Phase.Handoff:
                {
                    var colony = MainGameController.Instance?.Colony;
                    if (colony != null && colony.TerraformChapterActive)
                    {
                        phase = Phase.Terraform;
                        handoffStuck = 0;
                        return ChapterJson("wait", "terraform_start", 0, 400, "terraform chapter active");
                    }
                    string tick = MainGameChapterBot.Tick();
                    if (tick == "noop:not_in_chapter")
                    {
                        handoffStuck++;
                        if (handoffStuck > 40)
                            NoteGap($"handoff stuck {handoffStuck}x at week {colony?.Week}: victory/Keep Playing not found — {MainGameChapterBot.ButtonsDumpPublic()}");
                        return ChapterJson("wait", "handoff", 0, 500, tick);
                    }
                    handoffStuck = 0;
                    return MapChapterTick(tick, "handoff");
                }
                case Phase.Terraform:
                {
                    terraformTicks++;
                    string tick = MainGameChapterBot.Tick();
                    if (tick == "WON")
                    {
                        phase = Phase.Won;
                        return ChapterJson("done", "living_planet", 0, 0,
                            $"living planet won shifts={MainGameChapterBot.Shifts} gaps={gapLog.Count}");
                    }
                    if (tick.StartsWith("STOP:"))
                        return ChapterJson("done", "cancelled", 0, 0, tick.Substring(5));
                    if (tick == "noop:not_in_chapter")
                        NoteGap($"terraform noop at week {MainGameController.Instance?.Colony?.Week}");
                    return MapChapterTick(tick, "terraform");
                }
                default:
                    return ChapterJson("done", "living_planet", 0, 0, "already won");
            }
        }

        static string MapChapterTick(string tick, string phasePrefix)
        {
            if (string.IsNullOrEmpty(tick)) tick = "wait:empty";
            if (tick.StartsWith("ERR "))
                return ChapterJson("error", "chapter_bot", 0, 0, tick);
            if (tick.StartsWith("SHOT:"))
            {
                string shot = tick.Substring(5);
                return ChapterJson("wait", phasePrefix + "_" + shot, 0, 350, tick, screenshot: true);
            }
            if (tick.StartsWith("act:") || tick.StartsWith("wait:"))
                return ChapterJson("act", phasePrefix, 0, tick.StartsWith("wait:clock") ? 120 : 250, tick);
            return ChapterJson("act", phasePrefix, 0, 200, tick);
        }

        static string ChapterJson(string status, string phase, int xy, int waitMs, string message, bool screenshot = false)
        {
            var colony = MainGameController.Instance?.Colony;
            int cStep = colony?.MainGameStep ?? -1;
            int week = colony?.Week ?? -1;
            bool terraform = colony != null && colony.TerraformChapterActive;
            int milestone = colony?.TerraformMilestone ?? -1;
            int fps = Application.isPlaying
                ? Mathf.RoundToInt(1f / Mathf.Max(Time.unscaledDeltaTime, 0.0001f))
                : 0;
            long heapMb = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024);
            string fullPhase = phase;
            return $"{{\"status\":\"{status}\",\"phase\":\"{Escape(fullPhase)}\",\"xdotoolX\":{xy},\"xdotoolY\":{xy},\"waitMs\":{waitMs},\"screenshot\":{(screenshot ? "true" : "false")},\"clickMethod\":\"editor\",\"colonyStep\":{cStep},\"week\":{week},\"terraform\":{(terraform ? "true" : "false")},\"terraformMilestone\":{milestone},\"chapterShifts\":{MainGameChapterBot.Shifts},\"fps\":{fps},\"heapMb\":{heapMb},\"message\":\"{Escape(message)}\"}}";
        }

        static string Escape(string s) =>
            string.IsNullOrEmpty(s) ? "" : s.Replace("\\", "\\\\").Replace("\"", "\\\"");

        public static string StatusLog() =>
            MainGameUiPlaythrough.StatusLog() + "\n--- chapter ---\n" + MainGameChapterBot.Report()
            + (gapLog.Count > 0 ? "\n--- gaps ---\n" + GapLogText() : "");
    }
}
#endif