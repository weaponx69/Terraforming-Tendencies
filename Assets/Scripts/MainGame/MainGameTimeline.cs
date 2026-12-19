using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Card-populated timeline marks (survey done, building finished, research done) plus week/run context.
    /// Clickable marks are forward-only timed ETAs derived from open jobs — not story-step skips.
    /// </summary>
    public static class MainGameTimeline
    {
        public enum MarkKind
        {
            CardJob = 0,
            Context = 1,
            History = 2,
            Objective = 3,
            /// <summary>Mara / week-end comms — click replays audio; does not jump.</summary>
            Comms = 4
        }

        public struct Mark
        {
            public string Id;
            public string Label;
            public MarkKind Kind;
            /// <summary>Absolute game seconds from week 0 (Week * SecondsPerWeek + weekAccum).</summary>
            public double AbsoluteSeconds;
            public bool Clickable;
        }

        struct CommsEntry
        {
            public string Id;
            public string Label;
            public string Speaker;
            public string Role;
            public string Speech;
            public double AbsoluteSeconds;
        }

        static readonly List<CommsEntry> commsLog = new(32);

        /// <summary>Record a Mara week / opening line for the timeline (audio-only; no blocking card).</summary>
        public static void RecordComms(
            string id, string label, string speaker, string role, string speech, double absoluteSeconds)
        {
            if (string.IsNullOrEmpty(id)) return;
            for (int i = 0; i < commsLog.Count; i++)
            {
                if (commsLog[i].Id != id) continue;
                var e = commsLog[i];
                e.Label = label;
                e.Speaker = speaker;
                e.Role = role;
                e.Speech = speech;
                e.AbsoluteSeconds = absoluteSeconds;
                commsLog[i] = e;
                return;
            }
            commsLog.Add(new CommsEntry
            {
                Id = id,
                Label = string.IsNullOrEmpty(label) ? "Comms" : label,
                Speaker = speaker ?? "Mara Voss",
                Role = role ?? "Colony foreman",
                Speech = speech ?? "",
                AbsoluteSeconds = absoluteSeconds
            });
        }

        public static bool TryGetComms(string id, out string speaker, out string role, out string speech)
        {
            speaker = role = speech = null;
            for (int i = 0; i < commsLog.Count; i++)
            {
                if (commsLog[i].Id != id) continue;
                speaker = commsLog[i].Speaker;
                role = commsLog[i].Role;
                speech = commsLog[i].Speech;
                return true;
            }
            return false;
        }

        public static void ClearComms() => commsLog.Clear();
        public static void ClearCommsForTests() => ClearComms();

        /// <summary>Current absolute colony time (week index * week length + seconds into the week).</summary>
        public static double AbsoluteNow(MainGameColony colony, MainGameTimeLapse clock)
        {
            if (clock == null) return 0;
            int week = colony != null ? colony.Week : 0;
            return week * (double)MainGameTimeLapse.SecondsPerWeekNormal + clock.WeekSeconds;
        }

        public static void Collect(MainGameColony colony, MainGameTimeLapse clock, List<Mark> into)
        {
            into.Clear();
            if (colony == null || clock == null) return;

            double now = AbsoluteNow(colony, clock);
            AddWeekContext(clock, now, into);
            AddRunContext(colony, now, into);
            AddCommsMarks(into);
            AddCardJobs(colony, clock, now, into);
        }

        static void AddCommsMarks(List<Mark> into)
        {
            for (int i = 0; i < commsLog.Count; i++)
            {
                var e = commsLog[i];
                into.Add(new Mark
                {
                    Id = e.Id,
                    Label = Truncate(e.Label, 28),
                    Kind = MarkKind.Comms,
                    AbsoluteSeconds = e.AbsoluteSeconds,
                    Clickable = !string.IsNullOrEmpty(e.Speech)
                });
            }
        }

        static void AddWeekContext(MainGameTimeLapse clock, double nowAbs, List<Mark> into)
        {
            int week = (int)(nowAbs / MainGameTimeLapse.SecondsPerWeekNormal);
            double weekStart = week * (double)MainGameTimeLapse.SecondsPerWeekNormal;
            // Work-block ticks as non-clickable context on this week.
            void Ctx(string id, string label, float hour)
            {
                double abs = weekStart + hour * MainGameTimeLapse.SecondsPerHour;
                into.Add(new Mark
                {
                    Id = id,
                    Label = label,
                    Kind = MarkKind.Context,
                    AbsoluteSeconds = abs,
                    Clickable = false
                });
            }
            Ctx("ctx-wb1", "Work 1", MainGameWorkday.StartHour);
            Ctx("ctx-break", "Break", 12f);
            Ctx("ctx-wb2", "Work 2", 13f);
            Ctx("ctx-shift-end", "Shift end", MainGameWorkday.EndHour);
            Ctx("ctx-week-end", "7-day report", 24f * MainGameColonyTime.DaysPerWeek);
        }

        static void AddRunContext(MainGameColony colony, double nowAbs, List<Mark> into)
        {
            // Orientation only — completed major parts + current objective. Not jump targets.
            void Hist(string id, string label, bool done)
            {
                if (!done) return;
                into.Add(new Mark
                {
                    Id = id,
                    Label = label,
                    Kind = MarkKind.History,
                    AbsoluteSeconds = nowAbs,
                    Clickable = false
                });
            }
            Hist("hist-ice", "Ice found", colony.MainGameStep >= 1 || colony.HasSurveyedIce());
            Hist("hist-aq1", "First aquifer", colony.MainGameStep >= 2);
            Hist("hist-deep", "Deep-Core online", colony.MainGameStep >= 3);
            Hist("hist-beds", "Beds ready", colony.MainGameStep >= 4);
            Hist("hist-aq2", "Second ice", colony.MainGameStep >= 5);
            Hist("hist-storm", "Storm survived", colony.MainGameStep >= MainGameData.MainGameSteps);

            string obj = colony.ObjectiveText(out _, out _);
            if (!string.IsNullOrEmpty(obj))
            {
                into.Add(new Mark
                {
                    Id = "objective",
                    Label = Truncate(obj, 42),
                    Kind = MarkKind.Objective,
                    AbsoluteSeconds = nowAbs,
                    Clickable = false
                });
            }
        }

        static void AddCardJobs(MainGameColony colony, MainGameTimeLapse clock, double now, List<Mark> into)
        {
            // Survey Team in the field.
            var survey = MainGameSurveyMission.Instance;
            if (survey != null && survey.IsSearching)
            {
                float remainSec = survey.RemainingMissionSeconds();
                if (remainSec > 0.5f)
                {
                    double eta = ProjectWorkSeconds(now, remainSec);
                    if (eta > now + 0.5)
                    {
                        into.Add(new Mark
                        {
                            Id = "survey-done",
                            Label = "Survey done",
                            Kind = MarkKind.CardJob,
                            AbsoluteSeconds = eta,
                            Clickable = true
                        });
                    }
                }
            }

            // Open construction sites from building cards.
            for (int i = 0; i < colony.Board.Sites.Count; i++)
            {
                var s = colony.Board.Sites[i];
                if (s == null || s.Id == MainGameBuildingId.None) continue;
                float left = (MainGameColony.SiteWorkHoursTotal(s) - s.WorkHours) / System.Math.Max(1, colony.BuildCrewSizeForSite(s)); // HGW-233
                if (left < 0.05f) continue;
                // Uncrewed sites still show an ETA once crew can work; jump only progresses while crewed.
                double eta = ProjectWorkHours(now, left);
                string name = MainGameData.Get(s.Id).DisplayName;
                into.Add(new Mark
                {
                    Id = $"site-{s.Tile}-{(int)s.Id}",
                    Label = Truncate(name + " done", 28),
                    Kind = MarkKind.CardJob,
                    AbsoluteSeconds = eta,
                    Clickable = eta > now + 0.5
                });
            }

            // Research begun from the research card.
            if (colony.Research != null && colony.Research.Active != MainGameResearchId.None
                && colony.Research.WeeksRemaining > 0)
            {
                double eta = (colony.Week + colony.Research.WeeksRemaining)
                    * (double)MainGameTimeLapse.SecondsPerWeekNormal;
                if (eta > now + 0.5)
                {
                    into.Add(new Mark
                    {
                        Id = $"research-{(int)colony.Research.Active}",
                        Label = Truncate(MainGameResearch.DisplayName(colony.Research.Active) + " done", 28),
                        Kind = MarkKind.CardJob,
                        AbsoluteSeconds = eta,
                        Clickable = true
                    });
                }
            }
        }

        /// <summary>Advance absolute time until <paramref name="workSeconds"/> of work-hour calendar time have passed.</summary>
        public static double ProjectWorkSeconds(double fromAbs, float workSeconds)
        {
            float hours = workSeconds / MainGameTimeLapse.SecondsPerHour;
            return ProjectWorkHours(fromAbs, hours);
        }

        /// <summary>Advance absolute time until <paramref name="workHours"/> work-block hours have elapsed.</summary>
        public static double ProjectWorkHours(double fromAbs, float workHours)
        {
            if (workHours <= 0f) return fromAbs;
            double abs = System.Math.Max(0.0, fromAbs);
            float left = workHours;
            int guard = 0;
            const int MaxHours = 4000; // hard stop so a bad ETA cannot spin forever
            while (left > 1e-4f && guard++ < MaxHours)
            {
                double weekLen = MainGameTimeLapse.SecondsPerWeekNormal;
                double intoWeek = abs - System.Math.Floor(abs / weekLen + 1e-12) * weekLen;
                double intoDay = intoWeek % MainGameTimeLapse.SecondsPerDay;
                float hourFrac = (float)(intoDay / MainGameTimeLapse.SecondsPerHour);
                int hourIdx = Mathf.Clamp(Mathf.FloorToInt(hourFrac), 0, 23);
                float intoHour = hourFrac - hourIdx;
                bool work = MainGameWorkday.IsWorkHour(hourIdx + 0.05f);
                float remainInHour = Mathf.Max(1e-4f, 1f - intoHour);
                if (work)
                {
                    float take = Mathf.Min(left, remainInHour);
                    abs += take * MainGameTimeLapse.SecondsPerHour;
                    left -= take;
                }
                else
                    abs += remainInHour * MainGameTimeLapse.SecondsPerHour;
            }
            return abs;
        }

        static string Truncate(string s, int max)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= max) return s ?? "";
            return s.Substring(0, max - 1) + ".";
        }
    }
}
