using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    public enum ColonistVote { Approve, Mixed, Disapprove }

    /// <summary>HGW-178: what the Upgrade screen shows at the end of a round (crew self-upgrades and the approval vote).</summary>
    public sealed class MainGameRoundReport
    {
        public string JunctureId = "";
        public readonly List<string> CrewUpgrades = new();
        public int Approve, Mixed, Disapprove;
        public int ApprovalPercent;
        public int Satisfaction;
        public bool HasPrevious;
        public int PreviousApproval;
        public int SatisfactionDelta;
        public readonly List<string> Feedback = new();
    }

    /// <summary>
    /// HGW-178 (Brian t796u, 2026-12-17). When a round ends (its Upgrade screen opens), every colonist spends their own
    /// Upgrade Points by themselves, and the crew casts an approval vote grounded in their morale and living conditions.
    /// </summary>
    public sealed partial class MainGameColony
    {
        MainGameRoundReport roundReport;
        string roundVoteJuncture = "";
        bool roundHasPrev, roundHasLast;
        int roundPrevSatisfaction, roundPrevApproval, roundLastSatisfaction, roundLastApproval;

        /// <summary>Run once per Upgrade screen: crew self-upgrades, then the vote. Repeat calls return the same report.</summary>
        public MainGameRoundReport CloseRoundFor(string junctureId)
        {
            junctureId ??= "";
            if (roundReport != null && roundReport.JunctureId == junctureId) return roundReport;
            var r = new MainGameRoundReport { JunctureId = junctureId };
            foreach (var c in Roster) r.CrewUpgrades.Add(AutoUpgrade(c));
            CastRoundVote(r);
            roundReport = r;
            return r;
        }

        // ── Autonomous self-upgrades ─────────────────────────────────────────────

        /// <summary>
        /// Train Skill when affordable. If training is at most one screen's award away, save for it; otherwise put the
        /// spare points into their role's leaning attribute, then their lowest attribute.
        /// </summary>
        string AutoUpgrade(MainGameColonist c)
        {
            var did = new List<string>();
            for (int guard = 0; guard < 16 && c.UpgradePoints > 0; guard++)
            {
                int skillPrice = SkillTrainPrice(c, out _);
                if (skillPrice > 0 && skillPrice <= c.UpgradePoints && TryUpgradeSkill(c, out _))
                {
                    did.Add($"{SkillTitle(c.Skill)} {RoleName(c.Traits)}");
                    continue;
                }
                if (skillPrice > 0 && skillPrice - c.UpgradePoints <= MainGameData.UpgradePointsPrologueScreen) break;
                var pick = AutoAttributePick(c);
                if (pick == ColonistAttribute.Skill || !TryRaiseAttribute(c, pick, out _)) break;
                did.Add($"{pick} {ClampedAttribute(c.GetAttribute(pick))}");
            }

            string left = c.UpgradePoints > 0 ? $" · {c.UpgradePoints} pt{(c.UpgradePoints == 1 ? "" : "s")} saved" : "";
            int need = SkillTrainPrice(c, out _);
            string saving = need > 0 && c.UpgradePoints > 0 ? $" for {SkillTitle(ClampedSkill(c) + 1)} ({c.UpgradePoints}/{need})" : "";
            return did.Count > 0
                ? $"{c.Name} -> {string.Join(", ", did)}{left}{saving}"
                : $"{c.Name} ({SkillTitle(ClampedSkill(c))} {RoleName(c.Traits)}) -> no upgrade{left}{saving}";
        }

        static ColonistAttribute AutoAttributePick(MainGameColonist c)
        {
            var lean = LeaningFor(c.Traits);
            if (lean != ColonistAttribute.Skill && Affordable(c, lean)) return lean;
            var best = ColonistAttribute.Skill;
            int low = int.MaxValue;
            foreach (var a in RolledAttributes)
            {
                if (!Affordable(c, a)) continue;
                int v = ClampedAttribute(c.GetAttribute(a));
                if (v < low) { low = v; best = a; }
            }
            return best;
        }

        static bool Affordable(MainGameColonist c, ColonistAttribute a)
        {
            int price = AttributeRaisePrice(c, a);
            return price > 0 && price <= c.UpgradePoints;
        }

        // ── Approval vote ────────────────────────────────────────────────────────

        void CastRoundVote(MainGameRoundReport r)
        {
            int unpowered = 0;
            foreach (var t in Board.Tiles)
            {
                if (t.Building == MainGameBuildingId.None || t.Broken) continue;
                if (MainGameData.Get(t.Building).NeedsPower && !IsPowered(t.Index)) unpowered++;
            }
            bool crowded = ShuttleLanded && TotalBeds() < Colonists;
            bool airShort = Oxygen <= 0;

            var votes = new List<(MainGameColonist who, int score, ColonistVote vote, string say, string line)>();
            foreach (var c in Roster)
            {
                int score = Math.Clamp(c.Morale, 0, 100);
                string worst = null, best = null;
                int worstHit = 0, bestLift = 0;
                void Bad(bool when, int hit, string why) { if (!when) return; score -= hit; if (hit > worstHit) { worstHit = hit; worst = why; } }
                void Good(bool when, int lift, string why) { if (!when) return; score += lift; if (lift > bestLift) { bestLift = lift; best = why; } }

                Bad(airShort, 15, "The air ran thin this round. I counted every breath.");
                Bad(c.Thirsty, 15, "We were rationing water. Get the aquifers flowing first.");
                Bad(c.Hungry || c.HungryDaysThisWeek > 0, 12, "Meals ran short. Hard to work a shift on an empty stomach.");
                Bad(crowded, 10, $"The bunks are crowded. {Colonists} of us and only {TotalBeds()} beds.");
                Bad(c.MissedRest || c.Fatigue >= MainGameData.FatigueRestThreshold, 10, "I'm running on fumes. I never got my rest shift.");
                Bad(c.SickWeeksLeft > 0, 8, "The waste piled up and now I'm sick.");
                Bad(unpowered > 0, 8, unpowered == 1 ? "One of our buildings sat dark with no power." : $"{unpowered} buildings sat dark with no power.");
                Bad(DustStormActive, 5, "This dust storm has everyone on edge.");
                Good(c.CommonsDayOff, 6, "My day off in the Urban Green Commons did me a lot of good.");
                Good(c.HadDayOff && !c.CommonsDayOff, 3, "I got my day off and came back rested.");

                score = Math.Clamp(score, 0, 100);
                var vote = score >= 65 ? ColonistVote.Approve
                    : score < MainGameData.WorkThreshold ? ColonistVote.Disapprove
                    : ColonistVote.Mixed;
                string say = vote == ColonistVote.Approve
                    ? best ?? ApproveLines[Math.Abs(c.Id) % ApproveLines.Length]
                    : worst ?? (vote == ColonistVote.Mixed
                        ? "We're getting by, but the work is wearing us down."
                        : "I don't feel like anyone up top is listening.");
                votes.Add((c, score, vote, say, $"{c.Name} ({RoleName(c.Traits)}, {vote}): \"{say}\""));
                if (vote == ColonistVote.Approve) r.Approve++;
                else if (vote == ColonistVote.Mixed) r.Mixed++;
                else r.Disapprove++;
            }

            int n = votes.Count;
            r.ApprovalPercent = n > 0 ? (int)Math.Round((r.Approve + 0.5 * r.Mixed) * 100.0 / n) : 0;
            r.Satisfaction = Satisfaction;

            // Remember the last round's numbers once per screen, so a reload with the screen open keeps the same baseline.
            if (roundVoteJuncture != r.JunctureId)
            {
                roundHasPrev = roundHasLast;
                roundPrevSatisfaction = roundLastSatisfaction;
                roundPrevApproval = roundLastApproval;
                roundVoteJuncture = r.JunctureId;
            }
            r.HasPrevious = roundHasPrev;
            r.PreviousApproval = roundPrevApproval;
            r.SatisfactionDelta = roundHasPrev ? r.Satisfaction - roundPrevSatisfaction : 0;
            roundHasLast = true;
            roundLastSatisfaction = r.Satisfaction;
            roundLastApproval = r.ApprovalPercent;

            // Two or three voices: the unhappiest, the happiest, and one from the middle, never the same words twice.
            votes.Sort((a, b) => a.score.CompareTo(b.score));
            var order = new List<int> { 0, n - 1, n / 2 };
            for (int i = 1; i < n - 1; i++) order.Add(i);
            var usedWho = new HashSet<int>();
            var usedSay = new HashSet<string>();
            foreach (int i in order)
            {
                if (r.Feedback.Count >= 3) break;
                if (i < 0 || i >= n || usedWho.Contains(i) || usedSay.Contains(votes[i].say)) continue;
                usedWho.Add(i);
                usedSay.Add(votes[i].say);
                r.Feedback.Add(votes[i].line);
            }
        }

        static readonly string[] ApproveLines =
        {
            "Hot meals, a warm bunk and steady air. Keep it coming.",
            "Rested, fed and breathing easy. Ready for the next shift.",
            "The colony is in good hands. No complaints from me."
        };

        void ResetRoundVote()
        {
            roundReport = null;
            roundVoteJuncture = "";
            roundHasPrev = roundHasLast = false;
            roundPrevSatisfaction = roundPrevApproval = roundLastSatisfaction = roundLastApproval = 0;
        }

        void CaptureRoundVoteInto(MainGameColonySnapshot s)
        {
            s.roundVoteJuncture = roundVoteJuncture;
            s.roundHasPrev = roundHasPrev;
            s.roundPrevSatisfaction = roundPrevSatisfaction;
            s.roundPrevApproval = roundPrevApproval;
            s.roundHasLast = roundHasLast;
            s.roundLastSatisfaction = roundLastSatisfaction;
            s.roundLastApproval = roundLastApproval;
        }

        /// <summary>Older saves have none of these fields: they load as "no previous round".</summary>
        void ApplyRoundVote(MainGameColonySnapshot s)
        {
            roundReport = null;
            roundVoteJuncture = s.roundVoteJuncture ?? "";
            roundHasPrev = s.roundHasPrev;
            roundPrevSatisfaction = s.roundPrevSatisfaction;
            roundPrevApproval = s.roundPrevApproval;
            roundHasLast = s.roundHasLast;
            roundLastSatisfaction = s.roundLastSatisfaction;
            roundLastApproval = s.roundLastApproval;
        }
    }
}
