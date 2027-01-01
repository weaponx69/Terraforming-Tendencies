
using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    public sealed partial class MainGameColonist
    {
        // Brian 2026-12-20 (3:47 PM ET): hours worked in a role the colonist does not specialize in.
        public float RoleXpBuilder, RoleXpEngineer, RoleXpSurveyor, RoleXpScientist, RoleXpGrower, RoleXpHauler;

        public float RoleXp(ColonistTrait role) => role switch
        {
            ColonistTrait.Builder => RoleXpBuilder,
            ColonistTrait.Engineer => RoleXpEngineer,
            ColonistTrait.Surveyor => RoleXpSurveyor,
            ColonistTrait.Scientist => RoleXpScientist,
            ColonistTrait.Grower => RoleXpGrower,
            ColonistTrait.Hauler => RoleXpHauler,
            _ => 0f
        };

        public void AddRoleXp(ColonistTrait role, float hours)
        {
            switch (role)
            {
                case ColonistTrait.Builder: RoleXpBuilder += hours; break;
                case ColonistTrait.Engineer: RoleXpEngineer += hours; break;
                case ColonistTrait.Surveyor: RoleXpSurveyor += hours; break;
                case ColonistTrait.Scientist: RoleXpScientist += hours; break;
                case ColonistTrait.Grower: RoleXpGrower += hours; break;
                case ColonistTrait.Hauler: RoleXpHauler += hours; break;
            }
        }
    }

    /// <summary>
    /// Brian 2026-12-20 (3:46 PM ET): "any colonist should be able to do anything but maybe do it a lot slower when
    /// there is no one else to do it." When no qualified colonist is free for a role-gated job, an idle colonist of any
    /// role fills it at <see cref="SubstituteWorkSpeed"/> of normal speed. Qualified colonists are always picked first,
    /// and a qualified colonist who becomes free takes the job over from a substitute.
    /// A substitute gains 1 role XP per work hour on the job and becomes qualified at 300 role XP
    /// (the D&D 5e SRD 5.1 level-2 XP threshold; Brian 4:00 PM ET). Role XP is separate from the skill-upgrade Experience. Brian 3:52 PM ET: anyone can cross-train in anything; a high-level role (Engineer, Scientist)
    /// is learned by apprenticing with a Veteran or Expert of that role who is working at the same camp.
    /// </summary>
    public sealed partial class MainGameColony
    {
        public const float SubstituteWorkSpeed = 0.25f;
        /// <summary>D&D 5e SRD 5.1 level-2 threshold: role-learning XP needed to learn a new role.</summary>
        public const float RoleLearnXp = 300f;
        /// <summary>Role-learning XP per work hour spent covering that role as a substitute.</summary>
        public const float RoleXpPerWorkHour = 1f;
        const ColonistTrait HighLevelRoles = ColonistTrait.Engineer | ColonistTrait.Scientist;
        const ColonistTrait RepairSlot = ColonistTrait.Engineer | ColonistTrait.Builder;

        readonly Dictionary<int, float> repairFrac = new();
        readonly Dictionary<int, float> shipFitFrac = new();
        readonly Dictionary<int, float> scramFrac = new();

        /// <summary>Slice for fractional weekly amounts (substitute operators), keeping the remainder.</summary>
        int SliceF(string key, double weekly)
        {
            if (weekly <= 0) return 0;
            if (SettleScale >= 0.9999f) return (int)Math.Floor(weekly + 1e-9);
            sliceAcc.TryGetValue(key, out double acc);
            acc += weekly * (double)SettleScale;
            int whole = (int)Math.Floor(acc + 1e-9);
            sliceAcc[key] = acc - whole;
            return whole;
        }

        static bool Covers(MainGameColonist c, ColonistTrait slot) => c != null && (c.Traits & slot) != 0;

        /// <summary>Idle colonist of any role for a job nobody qualified is free for. Idle longest first.</summary>
        MainGameColonist PickSubstitute(List<MainGameColonist> exclude, bool emergency = false)
        {
            MainGameColonist best = null;
            foreach (var c in Roster)
            {
                if (!CanTakeNewJob(c, emergency)) continue;
                if (exclude != null && exclude.Contains(c)) continue;
                if (best == null || c.IdleSinceWeek < best.IdleSinceWeek
                    || (c.IdleSinceWeek == best.IdleSinceWeek && c.Id < best.Id)) best = c;
            }
            return best;
        }

        bool AnyIdleSubstitute(bool emergency = false) => PickSubstitute(null, emergency) != null;

        /// <summary>The role a slot teaches: its specialist role (Builder for Builder-or-Generalist slots).</summary>
        static ColonistTrait SlotRole(ColonistTrait slot)
        {
            if ((slot & ColonistTrait.Engineer) != 0 && (slot & ColonistTrait.Builder) == 0
                && (slot & ColonistTrait.Generalist) == 0) return ColonistTrait.Engineer;
            if (slot == RepairSlot) return ColonistTrait.Builder;
            return PrimaryTrait(slot);
        }

        /// <summary>
        /// Pairs the crew on a job with its slots: qualified crew take the slots they cover (tightest slot first),
        /// then anyone left over fills the remaining slots as substitutes.
        /// </summary>
        static void MapCrewToSlots(List<MainGameColonist> crew, ColonistTrait[] slots,
            List<MainGameColonist> subs, List<ColonistTrait> subSlots)
        {
            subs.Clear();
            subSlots.Clear();
            var open = new List<ColonistTrait>(slots);
            var left = new List<MainGameColonist>();
            foreach (var c in crew)
            {
                int match = -1;
                for (int i = 0; i < open.Count; i++)
                {
                    if (!Covers(c, open[i])) continue;
                    if (match < 0 || TraitCount(open[i]) < TraitCount(open[match])) match = i;
                }
                if (match >= 0) open.RemoveAt(match);
                else left.Add(c);
            }
            for (int i = 0; i < left.Count; i++)
            {
                subs.Add(left[i]);
                subSlots.Add(open.Count == 0 ? ColonistTrait.None : open[Math.Min(i, open.Count - 1)]);
            }
        }

        readonly List<MainGameColonist> mapSubs = new();
        readonly List<ColonistTrait> mapSubSlots = new();

        float CrewSpeedOnSlots(List<MainGameColonist> crew, ColonistTrait[] slots)
        {
            MapCrewToSlots(crew, slots, mapSubs, mapSubSlots);
            return crew.Count - mapSubs.Count * (1f - SubstituteWorkSpeed);
        }

        ColonistTrait[] RepairSlotsFor(int crewHoursLeft)
        {
            int n = Math.Max(1, RepairCrewWanted(crewHoursLeft));
            var a = new ColonistTrait[n];
            for (int i = 0; i < n; i++) a[i] = RepairSlot;
            return a;
        }

        /// <summary>Speed of one crew member on the job they are on now (1, or 0.25 for a substitute), and the role it teaches.</summary>
        float JobSpeedOf(MainGameColonist c, out ColonistTrait role)
        {
            role = ColonistTrait.None;
            if (c == null) return 1f;
            ColonistTrait[] slots = null;
            List<MainGameColonist> crew = null;
            ColonistTrait slot = ColonistTrait.None;
            switch (c.State)
            {
                case ColonistState.Building:
                    if (IsHydroRackBuilder(c))
                    {
                        slot = ColonistTrait.Builder | ColonistTrait.Generalist;
                        crew = new List<MainGameColonist>();
                        int home = HomeTileIndex();
                        foreach (var o in Roster)
                            if (o.State == ColonistState.Building && o.JobTile == home) crew.Add(o);
                    }
                    else if (IsCableCrew(c))
                    {
                        int n = Math.Max(1, EffectiveCableCrewSize);
                        slots = new ColonistTrait[n];
                        for (int i = 0; i < n; i++) slots[i] = BuilderSlot;
                        crew = new List<MainGameColonist>();
                        foreach (var o in Roster) if (IsCableCrew(o)) crew.Add(o);
                    }
                    else if (RepairOnTile(c.JobTile))
                    {
                        slots = RepairSlotsFor(Board.At(c.JobTile).RepairLeft);
                        crew = CrewAt(c.JobTile, ColonistState.Building);
                    }
                    else
                    {
                        foreach (var s in Board.Sites)
                            if (s.Tile == c.JobTile) { slots = BuildCrewForSite(s); break; }
                        if (slots == null) return 1f;
                        crew = CrewAt(c.JobTile, ColonistState.Building);
                    }
                    break;
                case ColonistState.Operating:
                    if (IsHydroRackOperator(c))
                    {
                        slot = ColonistTrait.Grower | ColonistTrait.Generalist;
                        crew = HydroOperators();
                    }
                    else if (c.JobTile >= 0 && c.JobTile < Board.Tiles.Count)
                    {
                        slot = OperatorFor(Board.At(c.JobTile).Building);
                        crew = CrewAt(c.JobTile, ColonistState.Operating);
                    }
                    break;
                case ColonistState.Researching:
                    slot = ColonistTrait.Scientist;
                    crew = new List<MainGameColonist>();
                    foreach (var o in Roster) if (o.State == ColonistState.Researching) crew.Add(o);
                    break;
            }
            if (crew == null) return 1f;
            if (slots == null)
            {
                if (slot == ColonistTrait.None) return 1f;
                slots = new ColonistTrait[Math.Max(1, crew.Count)];
                for (int i = 0; i < slots.Length; i++) slots[i] = slot;
            }
            var subs = new List<MainGameColonist>();
            var subSlots = new List<ColonistTrait>();
            MapCrewToSlots(crew, slots, subs, subSlots);
            int k = subs.IndexOf(c);
            if (k < 0) return 1f;
            role = subSlots[k] == ColonistTrait.None ? ColonistTrait.None : SlotRole(subSlots[k]);
            return SubstituteWorkSpeed;
        }

        /// <summary>Crew-hours a pad gains each work hour, substitutes at 0.25.</summary>
        public float SiteCrewWorkRate(MainGameSite site)
        {
            if (site == null) return 0f;
            var crew = CrewAt(site.Tile, ColonistState.Building);
            if (crew.Count == 0) return Math.Max(1, CountCrew(site.Tile, ColonistState.Building));
            return CrewSpeedOnSlots(crew, BuildCrewForSite(site));
        }

        float ShipFitCrewWorkRate()
        {
            int home = HomeTileIndex();
            if (home < 0) return 0f;
            var crew = new List<MainGameColonist>();
            foreach (var c in Roster)
                if (c.State == ColonistState.Building && c.JobTile == home) crew.Add(c);
            if (crew.Count == 0) return ShipFitCrewRate();
            return CrewSpeedOnSlots(crew, new[] { ColonistTrait.Builder | ColonistTrait.Generalist });
        }

        float RepairWorkRate(List<MainGameColonist> crew, int repairLeft)
        {
            float rate = 0f;
            var subs = new List<MainGameColonist>();
            var subSlots = new List<ColonistTrait>();
            MapCrewToSlots(crew, RepairSlotsFor(repairLeft), subs, subSlots);
            foreach (var c in crew)
            {
                float r = c.Skill >= MainGameData.ColonistSkillVeteran ? 2 : 1;
                if (subs.Contains(c)) r *= SubstituteWorkSpeed;
                rate += r;
            }
            return rate;
        }

        /// <summary>Whole crew-hours from a fractional rate, carrying the remainder.</summary>
        static int WholeHours(Dictionary<int, float> acc, int key, float amount)
        {
            acc.TryGetValue(key, out float a);
            a += amount;
            int whole = (int)Math.Floor(a + 1e-4f);
            acc[key] = a - whole;
            return whole;
        }

        float CableCrewSpeed()
        {
            var crew = new List<MainGameColonist>();
            foreach (var c in Roster) if (IsCableCrew(c)) crew.Add(c);
            if (crew.Count == 0) return 1f;
            int n = Math.Max(1, EffectiveCableCrewSize);
            var slots = new ColonistTrait[n];
            for (int i = 0; i < n; i++) slots[i] = BuilderSlot;
            return CrewSpeedOnSlots(crew, slots) / crew.Count;
        }

        /// <summary>Research lab-hours this work hour: 1 per researcher, 0.25 per substitute.</summary>
        public float StaffedResearchRate()
        {
            float n = 0f;
            foreach (var c in Roster)
                if (c.State == ColonistState.Researching)
                    n += c.Has(ColonistTrait.Scientist) ? 1f : SubstituteWorkSpeed;
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.ScienceLab || t.Broken) continue;
                if (!IsPowered(t.Index)) continue;
                var crew = CrewAt(t.Index, ColonistState.Operating);
                float labFactor = BypassOutputFactor(t); // breakdown decision events: jury-rigged lab, half
                n += CrewSpeedOnSlots(crew, new[] { LabOperator }) * labFactor;
                if (crew.Count == 0) n += CountCrew(t.Index, ColonistState.Operating) * labFactor;
            }
            return n;
        }

        readonly List<MainGameColonist> operatorCrewScratch = new();
        readonly ColonistTrait[] operatorSlotScratch = new ColonistTrait[1];

        float OperatorSpeedAt(int tile, ColonistTrait slot)
        {
            operatorCrewScratch.Clear();
            for (int i = 0; i < Roster.Count; i++)
            {
                var c = Roster[i];
                if (c.State == ColonistState.Operating && c.JobTile == tile)
                    operatorCrewScratch.Add(c);
            }
            if (operatorCrewScratch.Count == 0) return 1f;
            operatorSlotScratch[0] = slot;
            return CrewSpeedOnSlots(operatorCrewScratch, operatorSlotScratch);
        }

        bool RepairOnTileSafe(int tile) => tile >= 0 && tile < Board.Tiles.Count && RepairOnTile(tile);

        // ── Qualified colonists take over from substitutes ─────────────────────

        void HandOver(MainGameColonist sub, MainGameColonist qual, ColonistState state, int tile)
        {
            sub.TrySetState(ColonistState.Idle, Week);
            if (qual.State == ColonistState.Operating) qual.TrySetState(ColonistState.Idle, Week);
            if (!qual.TrySetState(state, Week, tile)) return;
            if (state == ColonistState.Building) StampBuilderArrival(qual, tile);
        }

        MainGameColonist IdleQualifiedFor(ColonistTrait slot, bool emergency = false) =>
            slot == ColonistTrait.None ? null : PickFor(slot, null, emergency);

        void PromoteQualifiedOverSubstitutes()
        {
            // Build pads
            foreach (var s in Board.Sites)
            {
                var slots = BuildCrewForSite(s);
                if (slots.Length == 0) continue;
                var crew = CrewAt(s.Tile, ColonistState.Building);
                var subs = new List<MainGameColonist>();
                var subSlots = new List<ColonistTrait>();
                MapCrewToSlots(crew, slots, subs, subSlots);
                bool emergency = IsEmergencySurvivalBuild(s.Id);
                for (int i = 0; i < subs.Count; i++)
                {
                    var q = IdleQualifiedFor(subSlots[i], emergency) ?? PickFromNonCriticalShift(subSlots[i], null, emergency);
                    if (q == null || q == subs[i]) continue;
                    HandOver(subs[i], q, ColonistState.Building, s.Tile);
                }
            }
            // Repairs
            foreach (var t in Board.Tiles)
            {
                if (!t.Broken || t.RepairLeft <= 0 || !t.RepairApproved) continue;
                var crew = CrewAt(t.Index, ColonistState.Building);
                var subs = new List<MainGameColonist>();
                var subSlots = new List<ColonistTrait>();
                MapCrewToSlots(crew, RepairSlotsFor(t.RepairLeft), subs, subSlots);
                foreach (var sub in subs)
                {
                    var q = IdleQualifiedFor(RepairSlot);
                    if (q == null) break;
                    HandOver(sub, q, ColonistState.Building, t.Index);
                }
            }
            // Cable
            if (cableJob != null)
            {
                var crew = new List<MainGameColonist>();
                foreach (var c in Roster) if (IsCableCrew(c)) crew.Add(c);
                int n = Math.Max(1, EffectiveCableCrewSize);
                var slots = new ColonistTrait[n];
                for (int i = 0; i < n; i++) slots[i] = BuilderSlot;
                var subs = new List<MainGameColonist>();
                var subSlots = new List<ColonistTrait>();
                MapCrewToSlots(crew, slots, subs, subSlots);
                foreach (var sub in subs)
                {
                    var q = IdleQualifiedFor(BuilderSlot);
                    if (q == null) break;
                    int tile = sub.JobTile;
                    HandOver(sub, q, ColonistState.Building, tile);
                }
            }
            // Ship fits
            if (ShipJobActive)
            {
                int home = HomeTileIndex();
                var crew = new List<MainGameColonist>();
                foreach (var c in Roster)
                    if (home >= 0 && c.State == ColonistState.Building && c.JobTile == home) crew.Add(c);
                var subs = new List<MainGameColonist>();
                var subSlots = new List<ColonistTrait>();
                MapCrewToSlots(crew, new[] { ColonistTrait.Builder | ColonistTrait.Generalist }, subs, subSlots);
                foreach (var sub in subs)
                {
                    var q = IdleQualifiedFor(ColonistTrait.Builder | ColonistTrait.Generalist, HydroJobActive);
                    if (q == null) break;
                    HandOver(sub, q, ColonistState.Building, home);
                }
            }
            // Operating shifts
            foreach (var t in Board.Tiles)
            {
                var slot = OperatorFor(t.Building);
                if (slot == ColonistTrait.None || t.Broken) continue;
                var crew = CrewAt(t.Index, ColonistState.Operating);
                var subs = new List<MainGameColonist>();
                var subSlots = new List<ColonistTrait>();
                MapCrewToSlots(crew, new[] { slot }, subs, subSlots);
                foreach (var sub in subs)
                {
                    var q = IdleQualifiedFor(slot);
                    if (q == null) break;
                    HandOver(sub, q, ColonistState.Operating, t.Index);
                }
            }
            if (AnyHydroRackComplete)
            {
                int home = HomeTileIndex();
                var crew = HydroOperators();
                var slots = new ColonistTrait[Math.Max(1, HydroCompleteCount())];
                for (int i = 0; i < slots.Length; i++) slots[i] = ColonistTrait.Grower | ColonistTrait.Generalist;
                var subs = new List<MainGameColonist>();
                var subSlots = new List<ColonistTrait>();
                MapCrewToSlots(crew, slots, subs, subSlots);
                foreach (var sub in subs)
                {
                    var q = IdleQualifiedFor(ColonistTrait.Grower | ColonistTrait.Generalist);
                    if (q == null) break;
                    HandOver(sub, q, ColonistState.Operating, home);
                }
            }
            // Research bench
            foreach (var c in new List<MainGameColonist>(Roster))
            {
                if (c.State != ColonistState.Researching || c.Has(ColonistTrait.Scientist)) continue;
                var q = IdleQualifiedFor(ColonistTrait.Scientist);
                if (q == null) break;
                c.TrySetState(ColonistState.Idle, Week);
                q.TrySetState(ColonistState.Researching, Week);
            }
        }

        /// <summary>Greenhouse / Hydroponics: a Grower or Generalist keeps the existing yield; anyone else covering grows at 25%.</summary>
        float GreenhouseCoverSpeed(MainGameColonist op, int tile)
        {
            if (op == null || op.Has(ColonistTrait.Grower | ColonistTrait.Generalist)) return 1f;
            return 0.5f; // non-Grower yield is already half; half of that is 25% of a Grower
        }

        float HydroCoverSpeed(MainGameColonist op)
        {
            if (op == null || op.Has(ColonistTrait.Grower | ColonistTrait.Generalist)) return 1f;
            var crew = HydroOperators();
            int complete = Math.Max(1, HydroCompleteCount());
            var slots = new ColonistTrait[complete];
            for (int i = 0; i < complete; i++) slots[i] = ColonistTrait.Grower | ColonistTrait.Generalist;
            var subs = new List<MainGameColonist>();
            var subSlots = new List<ColonistTrait>();
            MapCrewToSlots(crew, slots, subs, subSlots);
            return subs.Contains(op) ? 0.5f : 1f; // half of the already-halved non-Grower yield = 25% of a Grower
        }

        // ── Learning by doing ─────────────────────────────────────────────────

        /// <summary>A Veteran or Expert of the role, working at this camp, who can mentor an apprentice.</summary>
        MainGameColonist MentorFor(MainGameColonist apprentice, ColonistTrait role)
        {
            foreach (var m in Roster)
            {
                if (m == apprentice || !m.Has(role)) continue;
                if (m.Skill < MainGameData.ColonistSkillVeteran) continue;
                if (m.State == ColonistState.Building || m.State == ColonistState.Operating
                    || m.State == ColonistState.Researching) return m;
            }
            return null;
        }

        /// <summary>Ordinary roles are learned by doing; high-level roles need a working Veteran/Expert mentor at the camp.</summary>
        bool CanLearnRoleNow(MainGameColonist c, ColonistTrait role, out MainGameColonist mentor)
        {
            mentor = null;
            if (c == null) return false;
            if ((role & HighLevelRoles) == 0) return true;
            mentor = MentorFor(c, role);
            return mentor != null;
        }

        static string RoleWord(ColonistTrait role) => role switch
        {
            ColonistTrait.Builder => "Builder",
            ColonistTrait.Engineer => "Engineer",
            ColonistTrait.Surveyor => "Surveyor",
            ColonistTrait.Scientist => "Scientist",
            ColonistTrait.Grower => "Grower",
            ColonistTrait.Hauler => "Hauler",
            _ => "crew"
        };

        /// <summary>One work hour: every substitute on a job gains an hour of experience in that job's role.</summary>
        void CreditRoleExperienceHour(List<string> log)
        {
            foreach (var c in Roster)
            {
                if (c.State != ColonistState.Building && c.State != ColonistState.Operating
                    && c.State != ColonistState.Researching) continue;
                if (c.State == ColonistState.Building && BuilderTravelEnabled && c.WalkSecondsLeft > 0f) continue;
                float speed = JobSpeedOf(c, out var role);
                if (speed >= 0.999f || role == ColonistTrait.None || c.Has(role)) continue;
                if (!CanLearnRoleNow(c, role, out var mentor)) continue;
                c.AddRoleXp(role, RoleXpPerWorkHour);
                if (c.RoleXp(role) + 1e-3f < RoleLearnXp) continue;
                c.Traits |= role;
                string line = mentor != null
                    ? $"{c.Name} reached {(int)RoleLearnXp} {RoleWord(role)} XP by apprenticing with {mentor.Name}, learned the {RoleWord(role)} role, and now works it at full speed."
                    : $"{c.Name} reached {(int)RoleLearnXp} {RoleWord(role)} XP by doing the job, learned the {RoleWord(role)} role, and now works it at full speed.";
                log?.Add(line);
                GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(line);
            }
        }
    }
}

