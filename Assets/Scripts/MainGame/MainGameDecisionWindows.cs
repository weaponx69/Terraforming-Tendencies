using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    public enum MainGameEventCardKind
    {
        None = 0,
        Hunger = 1,
        Sickness = 2,
        DustStorm = 3,
        ColonistsOnTheWay = 4,
        ScientificDiscovery = 5
    }

    public enum MainGameEventWindowStyle
    {
        DarkUrgent = 0,
        LightDispatch = 1,
        CelebratoryDiscovery = 2
    }

    [Serializable]
    public class MainGameDecisionWindowEntry
    {
        public int kind;
        public int siteIndex;
        public string siteName = "";
        public int researchId;
        public bool hasDeadline;
        public float deadlineHoursLeft = -1f;
        public int priority; // 0 = urgent crisis, 1 = celebratory discovery, 2 = corporate dispatch
        public int createdWeek;

        public MainGameEventCardKind Kind => (MainGameEventCardKind)kind;
        public MainGameResearchId ResearchId => (MainGameResearchId)researchId;

        public MainGameEventWindowStyle Style => Kind switch
        {
            MainGameEventCardKind.ColonistsOnTheWay => MainGameEventWindowStyle.LightDispatch,
            MainGameEventCardKind.ScientificDiscovery => MainGameEventWindowStyle.CelebratoryDiscovery,
            _ => MainGameEventWindowStyle.DarkUrgent
        };

        public bool IsCrisis =>
            Kind == MainGameEventCardKind.Hunger
            || Kind == MainGameEventCardKind.Sickness
            || Kind == MainGameEventCardKind.DustStorm;

        public MainGameDecisionWindowEntry Clone() => new()
        {
            kind = kind,
            siteIndex = siteIndex,
            siteName = siteName ?? "",
            researchId = researchId,
            hasDeadline = hasDeadline,
            deadlineHoursLeft = deadlineHoursLeft,
            priority = priority,
            createdWeek = createdWeek
        };
    }

    [Serializable]
    public class MainGameDecisionCooldownSave
    {
        public int siteIndex;
        public int kind;
        public float hoursLeft;
    }

    public sealed partial class MainGameColony
    {
        // Per-site queues: siteIndex -> pending decision windows (ordered by priority, then least time left).
        readonly Dictionary<int, List<MainGameDecisionWindowEntry>> siteEventQueues = new();
        // Per-site cooldowns (continuous game hours) so deferred/expired windows don't immediately re-pop.
        readonly Dictionary<long, float> siteEventCooldownHours = new();
        // Currently presented window at the active site (saved back into its site queue on camp switch).
        MainGameDecisionWindowEntry openDecisionWindow;
        // Remote site crisis alert keys dismissed for now (does not clear the crisis or pause its deadline).
        readonly HashSet<string> dismissedRemoteCrisisKeys = new();

        float eventEvalAccumHours;
        const float EventEvalIntervalHours = 0.5f;
        const float DeferCooldownHours = 36f;     // 1.5 colony days before a deferred unresolved crisis re-surfaces
        const float ExpireCooldownHours = 48f;    // 2 colony days after an expired crisis penalty
        const float ActionCooldownHours = 24f;    // 1 colony day grace after player takes a constructive choice

        public MainGameDecisionWindowEntry OpenDecisionWindow => openDecisionWindow;

        static long CooldownKey(int siteIndex, MainGameEventCardKind kind) => ((long)siteIndex << 16) | (uint)kind;

        static string RemoteAlertKey(MainGameDecisionWindowEntry e) =>
            e == null ? "" : $"{e.siteIndex}:{(int)e.Kind}:{e.createdWeek}";

        List<MainGameDecisionWindowEntry> QueueForSite(int siteIndex)
        {
            if (!siteEventQueues.TryGetValue(siteIndex, out var list))
            {
                list = new List<MainGameDecisionWindowEntry>();
                siteEventQueues[siteIndex] = list;
            }
            return list;
        }

        public string SiteDisplayName(int siteIndex)
        {
            if (siteIndex >= 0 && siteIndex < PlanetSectors.Count)
                return PlanetSectors[siteIndex].Def.Name;
            return "Landing Basin";
        }

        bool IsSiteInhabited(int siteIndex)
        {
            if (siteIndex < 0 || siteIndex >= PlanetSectors.Count) return false;
            var s = PlanetSectors[siteIndex];
            // Founding crews on the way (!Founded) and sites with nobody there raise no windows.
            if (!s.Founded) return false;
            return CampCrewCount(siteIndex) > 0;
        }

        bool IsOnCooldown(int siteIndex, MainGameEventCardKind kind) =>
            siteEventCooldownHours.TryGetValue(CooldownKey(siteIndex, kind), out float h) && h > 0.01f;

        void SetCooldown(int siteIndex, MainGameEventCardKind kind, float hours)
        {
            siteEventCooldownHours[CooldownKey(siteIndex, kind)] = Mathf.Max(0f, hours);
        }

        /// <summary>
        /// Continuous real-time tick called from MainGameTimeLapse alongside AdvancePowerHours.
        /// Deadlines count down smoothly in continuous colony hours at BOTH the active site and all other founded sites.
        /// Nothing pauses when the player is away.
        /// </summary>
        public void AdvanceDecisionWindowHours(double deltaHours)
        {
            if (deltaHours <= 0.0 || ContractCancelled) return;
            float dh = (float)deltaHours;

            // 1. Tick cooldowns continuously across all sites.
            if (siteEventCooldownHours.Count > 0)
            {
                var keys = new List<long>(siteEventCooldownHours.Keys);
                for (int i = 0; i < keys.Count; i++)
                {
                    long k = keys[i];
                    float left = siteEventCooldownHours[k] - dh;
                    if (left <= 0f) siteEventCooldownHours.Remove(k);
                    else siteEventCooldownHours[k] = left;
                }
            }

            // 2. Tick deadlines continuously for ALL sites (active AND non-visited remote sites).
            TickAllSiteDeadlines(dh);

            // 3. Periodically evaluate crisis & heads-up triggers (active site + inhabited remote sites).
            eventEvalAccumHours += dh;
            if (eventEvalAccumHours >= EventEvalIntervalHours)
            {
                eventEvalAccumHours = 0f;
                EvaluateAllSiteEventTriggers();
            }
        }

        void TickAllSiteDeadlines(float dh)
        {
            // Also tick the open window's live deadline if it's timed (when clock is running).
            if (openDecisionWindow != null && openDecisionWindow.hasDeadline)
            {
                SyncLiveDeadline(openDecisionWindow, dh);
                if (openDecisionWindow.deadlineHoursLeft <= 0f)
                {
                    var expired = openDecisionWindow;
                    openDecisionWindow = null;
                    OnDecisionWindowExpired(expired);
                }
            }

            foreach (var kv in siteEventQueues)
            {
                int site = kv.Key;
                var list = kv.Value;
                bool inhabited = IsSiteInhabited(site);
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var e = list[i];
                    if (!inhabited)
                    {
                        list.RemoveAt(i);
                        continue;
                    }
                    if (!e.hasDeadline) continue;
                    SyncLiveDeadline(e, dh);
                    if (e.deadlineHoursLeft <= 0f)
                    {
                        list.RemoveAt(i);
                        OnDecisionWindowExpired(e);
                    }
                }
            }
        }

        void SyncLiveDeadline(MainGameDecisionWindowEntry e, float dh)
        {
            if (e == null || !e.hasDeadline) return;
            // For active-site storm & shuttle windows, stay locked to the exact continuous ETA.
            if (e.siteIndex == ActiveCampIndex)
            {
                if (e.Kind == MainGameEventCardKind.DustStorm && StormLandWeek >= 0 && !DustStormActive)
                {
                    e.deadlineHoursLeft = Mathf.Max(0f, (float)HoursUntilWeekMark(StormLandWeek));
                    return;
                }
                if (e.Kind == MainGameEventCardKind.ColonistsOnTheWay && ShuttleLandWeek >= 0 && !ShuttleLanded)
                {
                    e.deadlineHoursLeft = Mathf.Max(0f, (float)HoursUntilWeekMark(ShuttleLandWeek));
                    return;
                }
            }
            e.deadlineHoursLeft = Mathf.Max(0f, e.deadlineHoursLeft - dh);
        }

        void OnDecisionWindowExpired(MainGameDecisionWindowEntry e)
        {
            if (e == null) return;
            SetCooldown(e.siteIndex, e.Kind, ExpireCooldownHours);
            string site = string.IsNullOrEmpty(e.siteName) ? SiteDisplayName(e.siteIndex) : e.siteName;

            if (e.siteIndex == ActiveCampIndex)
            {
                switch (e.Kind)
                {
                    case MainGameEventCardKind.Hunger:
                        Satisfaction = Math.Max(0, Satisfaction - 6);
                        GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote($"{site}: Food shortage went unanswered — morale dropped.");
                        break;
                    case MainGameEventCardKind.Sickness:
                        Satisfaction = Math.Max(0, Satisfaction - 5);
                        GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote($"{site}: Sickness spread while unaddressed — morale dropped.");
                        break;
                    case MainGameEventCardKind.DustStorm:
                        GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote($"{site}: The dust storm arrived.");
                        break;
                    case MainGameEventCardKind.ColonistsOnTheWay:
                        GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote($"{site}: Corporate shuttle arrival window elapsed.");
                        break;
                }
            }
            else if (e.IsCrisis)
            {
                GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote($"{site}: Unanswered {CrisisShortLabel(e.Kind)} deadline expired while away.");
            }
        }

        public void EvaluateAllSiteEventTriggers()
        {
            if (ContractCancelled) return;
            EvaluateActiveSiteTriggers();
            EvaluateRemoteSiteTriggers();
            PruneResolvedWindows();
        }

        void EvaluateActiveSiteTriggers()
        {
            int site = ActiveCampIndex;
            if (!IsSiteInhabited(site)) return;

            // 1. Hunger: warn well before critical (under 4 colony days of rations or anyone hungry).
            float foodDays = ActiveFoodRunwayDays();
            bool anyHungry = AnyColonistHungry();
            if ((foodDays < 4.0f || anyHungry) && !HasWindowFor(site, MainGameEventCardKind.Hunger) && !IsOnCooldown(site, MainGameEventCardKind.Hunger))
            {
                float deadlineH = Mathf.Clamp(Mathf.Max(1f, foodDays) * 24f, 24f, 96f);
                EnqueueEventWindow(new MainGameDecisionWindowEntry
                {
                    kind = (int)MainGameEventCardKind.Hunger,
                    siteIndex = site,
                    siteName = SiteDisplayName(site),
                    hasDeadline = true,
                    deadlineHoursLeft = deadlineH,
                    priority = 0,
                    createdWeek = Week
                });
            }

            // 2. Sickness: any sick crew, or waste backlog alongside offline/unrepaired life-support.
            int sickCount = ActiveSickCount();
            bool repairNeeded = HasPendingRepairSignoffs(out _);
            if ((sickCount > 0 || (WasteBacklog >= Math.Max(4, Roster.Count) && repairNeeded))
                && !HasWindowFor(site, MainGameEventCardKind.Sickness) && !IsOnCooldown(site, MainGameEventCardKind.Sickness))
            {
                EnqueueEventWindow(new MainGameDecisionWindowEntry
                {
                    kind = (int)MainGameEventCardKind.Sickness,
                    siteIndex = site,
                    siteName = SiteDisplayName(site),
                    hasDeadline = true,
                    deadlineHoursLeft = 96f, // 4 colony days
                    priority = 0,
                    createdWeek = Week
                });
            }

            // 3. The Dust Storm Draws Near: warn well ahead of storm landfall (within 21 colony days, before it hits).
            if (StormLandWeek >= 0 && !DustStormActive)
            {
                float stormHours = (float)HoursUntilWeekMark(StormLandWeek);
                if (stormHours > 0.5f && stormHours <= 21f * 24f
                    && !HasWindowFor(site, MainGameEventCardKind.DustStorm) && !IsOnCooldown(site, MainGameEventCardKind.DustStorm))
                {
                    EnqueueEventWindow(new MainGameDecisionWindowEntry
                    {
                        kind = (int)MainGameEventCardKind.DustStorm,
                        siteIndex = site,
                        siteName = SiteDisplayName(site),
                        hasDeadline = true,
                        deadlineHoursLeft = stormHours,
                        priority = 0,
                        createdWeek = Week
                    });
                }
            }

            // 4. Colonists on the Way: lighter heads-up before corporate shuttle lands when beds < goal.
            if (ShuttleLandWeek >= 0 && !ShuttleLanded && TotalBeds() < MainGameData.BedsGoal)
            {
                float shuttleHours = (float)HoursUntilWeekMark(ShuttleLandWeek);
                if (shuttleHours > 0.5f && shuttleHours <= 28f * 24f
                    && !HasWindowFor(site, MainGameEventCardKind.ColonistsOnTheWay) && !IsOnCooldown(site, MainGameEventCardKind.ColonistsOnTheWay))
                {
                    EnqueueEventWindow(new MainGameDecisionWindowEntry
                    {
                        kind = (int)MainGameEventCardKind.ColonistsOnTheWay,
                        siteIndex = site,
                        siteName = SiteDisplayName(site),
                        hasDeadline = true,
                        deadlineHoursLeft = shuttleHours,
                        priority = 2,
                        createdWeek = Week
                    });
                }
            }
        }

        void EvaluateRemoteSiteTriggers()
        {
            for (int i = 0; i < PlanetSectors.Count; i++)
            {
                if (i == ActiveCampIndex) continue;
                var s = PlanetSectors[i];
                // Founding crews on the way (!Founded) and empty sites (Crew.Count == 0) raise no windows.
                if (!s.Founded || s.Crew.Count <= 0) continue;

                // Remote food shortage: under 4 days of rations for that site's crew, or stalled out of food.
                int dailyEat = Math.Max(1, s.Crew.Count * MainGameData.RationsPerColonistPerDay);
                float remoteFoodDays = s.Rations / (float)dailyEat;
                if ((s.Stalled || remoteFoodDays < 4.0f)
                    && !HasWindowFor(i, MainGameEventCardKind.Hunger) && !IsOnCooldown(i, MainGameEventCardKind.Hunger))
                {
                    float deadlineH = Mathf.Clamp(Mathf.Max(1f, remoteFoodDays) * 24f, 24f, 96f);
                    EnqueueEventWindow(new MainGameDecisionWindowEntry
                    {
                        kind = (int)MainGameEventCardKind.Hunger,
                        siteIndex = i,
                        siteName = s.Def.Name,
                        hasDeadline = true,
                        deadlineHoursLeft = deadlineH,
                        priority = 0,
                        createdWeek = Week
                    });
                }
            }
        }

        /// <summary>Called from MainGameTech.ApplyResearchUnlocks whenever a research project finishes.</summary>
        public void EnqueueScientificDiscovery(MainGameResearchId researchId)
        {
            if (researchId == MainGameResearchId.None) return;
            int site = ActiveCampIndex;
            if (!IsSiteInhabited(site)) return;
            // Avoid duplicate discovery windows for the same research id.
            if (openDecisionWindow != null && openDecisionWindow.Kind == MainGameEventCardKind.ScientificDiscovery && openDecisionWindow.ResearchId == researchId)
                return;
            var q = QueueForSite(site);
            for (int i = 0; i < q.Count; i++)
                if (q[i].Kind == MainGameEventCardKind.ScientificDiscovery && q[i].ResearchId == researchId)
                    return;

            EnqueueEventWindow(new MainGameDecisionWindowEntry
            {
                kind = (int)MainGameEventCardKind.ScientificDiscovery,
                siteIndex = site,
                siteName = SiteDisplayName(site),
                researchId = (int)researchId,
                hasDeadline = false,
                deadlineHoursLeft = -1f,
                priority = 1,
                createdWeek = Week
            });
        }

        void EnqueueEventWindow(MainGameDecisionWindowEntry entry)
        {
            if (entry == null) return;
            var q = QueueForSite(entry.siteIndex);
            q.Add(entry);
            SortSiteQueue(q);
        }

        static void SortSiteQueue(List<MainGameDecisionWindowEntry> q)
        {
            q.Sort((a, b) =>
            {
                int p = a.priority.CompareTo(b.priority);
                if (p != 0) return p;
                float da = a.hasDeadline ? a.deadlineHoursLeft : float.MaxValue;
                float db = b.hasDeadline ? b.deadlineHoursLeft : float.MaxValue;
                return da.CompareTo(db);
            });
        }

        bool HasWindowFor(int siteIndex, MainGameEventCardKind kind)
        {
            if (openDecisionWindow != null && openDecisionWindow.siteIndex == siteIndex && openDecisionWindow.Kind == kind)
                return true;
            if (!siteEventQueues.TryGetValue(siteIndex, out var q)) return false;
            for (int i = 0; i < q.Count; i++)
                if (q[i].Kind == kind) return true;
            return false;
        }

        bool IsConditionStillValid(MainGameDecisionWindowEntry e)
        {
            if (e == null || !IsSiteInhabited(e.siteIndex)) return false;
            if (e.Kind == MainGameEventCardKind.ScientificDiscovery) return true;

            if (e.siteIndex == ActiveCampIndex)
            {
                return e.Kind switch
                {
                    MainGameEventCardKind.Hunger => ActiveFoodRunwayDays() < 5.0f || AnyColonistHungry(),
                    MainGameEventCardKind.Sickness => ActiveSickCount() > 0 || (WasteBacklog >= Math.Max(4, Roster.Count) && HasPendingRepairSignoffs(out _)),
                    MainGameEventCardKind.DustStorm => StormLandWeek >= 0 && !DustStormActive && HoursUntilWeekMark(StormLandWeek) > 0f,
                    MainGameEventCardKind.ColonistsOnTheWay => ShuttleLandWeek >= 0 && !ShuttleLanded && TotalBeds() < MainGameData.BedsGoal,
                    _ => false
                };
            }
            else
            {
                var s = PlanetSectors[e.siteIndex];
                if (e.Kind == MainGameEventCardKind.Hunger)
                {
                    int dailyEat = Math.Max(1, s.Crew.Count * MainGameData.RationsPerColonistPerDay);
                    return s.Stalled || (s.Rations / (float)dailyEat) < 5.0f;
                }
                return true;
            }
        }

        void PruneResolvedWindows()
        {
            foreach (var kv in siteEventQueues)
            {
                var q = kv.Value;
                for (int i = q.Count - 1; i >= 0; i--)
                {
                    if (!IsConditionStillValid(q[i]))
                        q.RemoveAt(i);
                }
            }
        }

        /// <summary>Pop the next highest-priority valid decision window for the active site, if none is open.</summary>
        public MainGameDecisionWindowEntry TryPopNextActiveDecisionWindow()
        {
            if (openDecisionWindow != null) return openDecisionWindow;
            int site = ActiveCampIndex;
            if (!siteEventQueues.TryGetValue(site, out var q) || q.Count == 0) return null;
            SortSiteQueue(q);
            while (q.Count > 0)
            {
                var next = q[0];
                q.RemoveAt(0);
                if (!IsConditionStillValid(next)) continue;
                openDecisionWindow = next;
                return openDecisionWindow;
            }
            return null;
        }

        public void CompleteOpenDecisionWindow(bool deferred)
        {
            if (openDecisionWindow == null) return;
            var e = openDecisionWindow;
            openDecisionWindow = null;
            if (e.Kind != MainGameEventCardKind.ScientificDiscovery)
                SetCooldown(e.siteIndex, e.Kind, deferred ? DeferCooldownHours : ActionCooldownHours);
        }

        /// <summary>
        /// Called before switching camps: any currently open window at the camp being left is saved back to that site's
        /// queue — not lost and not answered — so it is waiting when the player returns.
        /// </summary>
        public void OnBeforeCampSwitch()
        {
            if (openDecisionWindow != null)
            {
                var q = QueueForSite(openDecisionWindow.siteIndex);
                q.Insert(0, openDecisionWindow);
                SortSiteQueue(q);
                openDecisionWindow = null;
            }
        }

        // ── Cross-site alerts & markers (never auto-switches camps) ─────────────────────────

        public bool TryGetMostUrgentRemoteCrisis(out MainGameDecisionWindowEntry crisis)
        {
            crisis = null;
            float bestDeadline = float.MaxValue;
            int bestPriority = int.MaxValue;

            foreach (var kv in siteEventQueues)
            {
                int site = kv.Key;
                if (site == ActiveCampIndex) continue;
                if (!IsSiteInhabited(site)) continue;
                var q = kv.Value;
                for (int i = 0; i < q.Count; i++)
                {
                    var e = q[i];
                    if (!e.IsCrisis) continue;
                    if (dismissedRemoteCrisisKeys.Contains(RemoteAlertKey(e))) continue;
                    float d = e.hasDeadline ? e.deadlineHoursLeft : float.MaxValue;
                    if (e.priority < bestPriority || (e.priority == bestPriority && d < bestDeadline))
                    {
                        bestPriority = e.priority;
                        bestDeadline = d;
                        crisis = e;
                    }
                }
            }
            return crisis != null;
        }

        public void DismissRemoteCrisisAlert(MainGameDecisionWindowEntry crisis)
        {
            if (crisis == null) return;
            dismissedRemoteCrisisKeys.Add(RemoteAlertKey(crisis));
        }

        /// <summary>Short crisis summary for Camp Switcher & Planet Map markers (empty when no crisis at that site).</summary>
        public string GetSiteCrisisMarker(int siteIndex)
        {
            if (!IsSiteInhabited(siteIndex)) return "";
            MainGameDecisionWindowEntry best = null;
            if (openDecisionWindow != null && openDecisionWindow.siteIndex == siteIndex && openDecisionWindow.IsCrisis)
                best = openDecisionWindow;
            if (best == null && siteEventQueues.TryGetValue(siteIndex, out var q))
            {
                for (int i = 0; i < q.Count; i++)
                {
                    if (!q[i].IsCrisis) continue;
                    if (best == null || q[i].priority < best.priority
                        || (q[i].priority == best.priority && q[i].deadlineHoursLeft < best.deadlineHoursLeft))
                        best = q[i];
                }
            }
            if (best == null) return "";
            string label = CrisisShortLabel(best.Kind);
            return best.hasDeadline ? $"{label} ({FormatEventCountdown(best.deadlineHoursLeft)})" : label;
        }

        public bool AnyRemoteSiteHasCrisis(out int siteIndex, out string summary)
        {
            siteIndex = -1;
            summary = "";
            float bestDeadline = float.MaxValue;
            for (int i = 0; i < PlanetSectors.Count; i++)
            {
                if (i == ActiveCampIndex || !IsSiteInhabited(i)) continue;
                if (!siteEventQueues.TryGetValue(i, out var q)) continue;
                for (int j = 0; j < q.Count; j++)
                {
                    var e = q[j];
                    if (!e.IsCrisis) continue;
                    float d = e.hasDeadline ? e.deadlineHoursLeft : float.MaxValue;
                    if (d < bestDeadline)
                    {
                        bestDeadline = d;
                        siteIndex = i;
                        summary = $"{PlanetSectors[i].Def.Name}: {CrisisShortLabel(e.Kind)}";
                    }
                }
            }
            return siteIndex >= 0;
        }

        public static string CrisisShortLabel(MainGameEventCardKind kind) => kind switch
        {
            MainGameEventCardKind.Hunger => "food running low",
            MainGameEventCardKind.Sickness => "sickness spreading",
            MainGameEventCardKind.DustStorm => "dust storm approaching",
            MainGameEventCardKind.ColonistsOnTheWay => "colonists on the way",
            _ => "colony alert"
        };

        public static string FormatEventCountdown(float hours)
        {
            if (hours <= 0.5f) return "imminent";
            if (hours < 24f)
            {
                int h = Mathf.Max(1, Mathf.CeilToInt(hours));
                return h == 1 ? "1 hour" : $"{h} hours";
            }
            int days = Mathf.FloorToInt(hours / 24f);
            int remH = Mathf.FloorToInt(hours - days * 24f);
            if (days >= 2 || remH == 0)
                return days == 1 ? "1 day" : $"{days} days";
            return $"{days}d {remH}h";
        }

        // ── Live Colony Metrics for Event Card Text & Status Bars ───────────────────────────

        public float ActiveFoodRunwayDays()
        {
            int dailyEat = Math.Max(1, Roster.Count * MainGameData.RationsPerColonistPerDay);
            return Rations / (float)dailyEat;
        }

        public int TargetMealStock() => Math.Max(16, Roster.Count * MainGameData.RationsPerColonistPerDay * 7);

        public bool AnyColonistHungry()
        {
            for (int i = 0; i < Roster.Count; i++)
                if (Roster[i].Hungry) return true;
            return false;
        }

        public int ActiveSickCount()
        {
            int n = 0;
            for (int i = 0; i < Roster.Count; i++)
                if (Roster[i].SickWeeksLeft > 0) n++;
            return n;
        }

        public bool HasPendingRepairSignoffs(out int count)
        {
            count = 0;
            for (int i = 0; i < Board.Tiles.Count; i++)
                if (NeedsRepairSignoff(i)) count++;
            return count > 0;
        }

        /// <summary>Approves repair sign-off for waiting broken buildings so colonists walk out and repair them normally.</summary>
        public int ApproveAllWaitingRepairs(out string summary)
        {
            int approved = 0;
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                if (!NeedsRepairSignoff(i)) continue;
                if (ApproveRepair(i, out _)) approved++;
            }
            summary = approved == 0
                ? "No offline facilities are waiting for repair sign-off."
                : approved == 1 ? "Approved repair sign-off for 1 facility — crew will head out."
                : $"Approved repair sign-off for {approved} facilities — crew will head out.";
            return approved;
        }

        public void GetStormProofPowerSummary(out int stormProofKw, out int demandKw)
        {
            stormProofKw = 0;
            demandKw = 0;
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                var t = Board.At(i);
                if (t.Building == MainGameBuildingId.None || t.Broken) continue;
                if (t.Building == MainGameBuildingId.Kilopower)
                    stormProofKw += MainGameData.KilopowerPowerOutput;
                else if (t.Building == MainGameBuildingId.WindTurbine)
                    stormProofKw += Math.Max(1, MainGameData.Get(MainGameBuildingId.WindTurbine).PowerOutput);
                else if (t.Building == MainGameBuildingId.SmallReactor && t.ScramLeft <= 0)
                    stormProofKw += MainGameData.SmallReactorPowerOutput;
                else if (t.Building == MainGameBuildingId.ColonyReactor && t.ScramLeft <= 0)
                    stormProofKw += MainGameData.ColonyReactorPowerOutput;

                int use = MainGameData.PowerLoadKw(t.Building);
                if (use > 0) demandKw += use;
            }
            if (demandKw <= 0) demandKw = 10;
        }

        /// <summary>
        /// Strict research-lock & hand check for decision-window building card choices.
        /// Research locks NEVER get touched. Returns true ONLY when the card is genuinely unlocked (or in cargo)
        /// AND currently playable from the player's hand.
        /// </summary>
        public bool CanStartBuildingCardFromEvent(MainGameBuildingId id, string cardSearchName, out string reason)
        {
            reason = "";
            // Strict research gate check for research-gated buildings (never bypasses research locks!).
            var reqResearch = RequiredResearchForBuilding(id);
            if (reqResearch != MainGameResearchId.None && !Research.IsUnlocked(reqResearch))
            {
                reason = $"Locked behind {MainGameResearch.DisplayName(reqResearch)} research.";
                return false;
            }
            if (id == MainGameBuildingId.Kilopower)
            {
                if (!KilopowerInCargo)
                {
                    reason = "No Kilopower Unit left in ship cargo.";
                    return false;
                }
            }
            else if (!Unlocked.Contains(id))
            {
                reason = $"{MainGameData.Get(id).DisplayName} card is not unlocked yet.";
                return false;
            }

            // Check that the card is actually in the player's hand right now.
            var deck = GameDevTV.RTS.Player.CardDeckController.Instance;
            if (deck != null)
            {
                bool inHand = false;
                var hand = deck.Hand;
                for (int i = 0; i < hand.Count; i++)
                {
                    var card = hand[i];
                    if (card is not GameDevTV.RTS.Player.UnlockBuildingCardSO b || b.buildingToUnlock == null) continue;
                    string cn = card.cardName ?? card.name ?? "";
                    string bn = b.buildingToUnlock.Name ?? "";
                    if (cn.IndexOf(cardSearchName, StringComparison.OrdinalIgnoreCase) >= 0
                        || bn.IndexOf(cardSearchName, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        inHand = true;
                        break;
                    }
                }
                if (!inHand)
                {
                    reason = $"{MainGameData.Get(id).DisplayName} card is not in your hand right now.";
                    return false;
                }
            }
            return true;
        }

        public static MainGameResearchId RequiredResearchForBuilding(MainGameBuildingId id)
        {
            foreach (var n in MainGameTechTree.Nodes)
            {
                if (n.Unlocks == null) continue;
                for (int i = 0; i < n.Unlocks.Length; i++)
                    if (n.Unlocks[i] == id) return n.Id;
            }
            return MainGameResearchId.None;
        }

        // ── Save / Load (backward compatible with old saves) ────────────────────────────────

        void CaptureDecisionWindows(MainGameColonySnapshot s)
        {
            s.decisionWindows.Clear();
            s.decisionCooldowns.Clear();
            if (openDecisionWindow != null)
                s.decisionWindows.Add(openDecisionWindow.Clone());
            foreach (var kv in siteEventQueues)
            {
                var q = kv.Value;
                for (int i = 0; i < q.Count; i++)
                    s.decisionWindows.Add(q[i].Clone());
            }
            foreach (var kv in siteEventCooldownHours)
            {
                if (kv.Value <= 0.01f) continue;
                s.decisionCooldowns.Add(new MainGameDecisionCooldownSave
                {
                    siteIndex = (int)(kv.Key >> 16),
                    kind = (int)(kv.Key & 0xFFFF),
                    hoursLeft = kv.Value
                });
            }
        }

        void RestoreDecisionWindows(MainGameColonySnapshot s)
        {
            siteEventQueues.Clear();
            siteEventCooldownHours.Clear();
            openDecisionWindow = null;
            dismissedRemoteCrisisKeys.Clear();
            if (s.decisionWindows != null)
            {
                for (int i = 0; i < s.decisionWindows.Count; i++)
                {
                    var e = s.decisionWindows[i];
                    if (e == null || e.Kind == MainGameEventCardKind.None) continue;
                    EnqueueEventWindow(e.Clone());
                }
            }
            if (s.decisionCooldowns != null)
            {
                for (int i = 0; i < s.decisionCooldowns.Count; i++)
                {
                    var cd = s.decisionCooldowns[i];
                    if (cd == null || cd.hoursLeft <= 0.01f) continue;
                    siteEventCooldownHours[CooldownKey(cd.siteIndex, (MainGameEventCardKind)cd.kind)] = cd.hoursLeft;
                }
            }
        }

        static void ShareDecisionWindowsAcrossCamps(MainGameColonySnapshot from, MainGameColonySnapshot to)
        {
            if (from == null || to == null) return;
            to.decisionWindows = new List<MainGameDecisionWindowEntry>();
            if (from.decisionWindows != null)
                for (int i = 0; i < from.decisionWindows.Count; i++)
                    if (from.decisionWindows[i] != null) to.decisionWindows.Add(from.decisionWindows[i].Clone());

            to.decisionCooldowns = new List<MainGameDecisionCooldownSave>();
            if (from.decisionCooldowns != null)
                for (int i = 0; i < from.decisionCooldowns.Count; i++)
                    if (from.decisionCooldowns[i] != null)
                        to.decisionCooldowns.Add(new MainGameDecisionCooldownSave
                        {
                            siteIndex = from.decisionCooldowns[i].siteIndex,
                            kind = from.decisionCooldowns[i].kind,
                            hoursLeft = from.decisionCooldowns[i].hoursLeft
                        });
        }
    }
}

