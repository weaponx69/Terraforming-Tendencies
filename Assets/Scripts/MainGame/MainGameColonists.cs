using System.Linq;
using System;
using System.Collections.Generic;
using System.Text;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>What a colonist is able to do. A colonist has one or two.</summary>
    [Flags]
    public enum ColonistTrait
    {
        None = 0,
        Builder = 1 << 0,
        Engineer = 1 << 1,
        Surveyor = 1 << 2,
        Scientist = 1 << 3,
        Grower = 1 << 4,
        Hauler = 1 << 5,
        Generalist = 1 << 6
    }

    /// <summary>What a colonist is doing right now (the state machine).</summary>
    public enum ColonistState
    {
        Idle = 0,
        Building,
        Operating,
        Surveying,
        Researching,
        Resting,
        Sick,
        SuitingUp,
        Deployed,
        /// <summary>HGW-425: standing QRF team member on standby at the station (off normal camp work).</summary>
        QrfStandby
    }

    /// <summary>
    /// Colonist attributes (PK item 13). <see cref="Skill"/> is the existing skill level 1–4;
    /// the other five run 1–5 with 3 as neutral (no effect).
    /// </summary>
    public enum ColonistAttribute
    {
        Skill,
        Endurance,
        Temperament,
        Sociability,
        Resilience,
        Curiosity
    }

    /// <summary>
    /// One named colonist on the roster: who they are (traits, morale, fatigue, needs)
    /// and what they are doing (<see cref="State"/>).
    /// Spec: docs/specs/2026-11-30-autonomous-colonists-design.md
    /// </summary>
    public sealed partial class MainGameColonist
    {
        /// <summary>Arrival order (0 = first off the lander). Used to break ties.</summary>
        public int Id;
        /// <summary>Brian 2026-12-20 (t1389u/t1390u): camp sector this colonist is at (0 = Landing Basin), or
        /// MainGameColony.TravellingLocation while travelling. Written by SyncColonistLocations from the roster they are on.</summary>
        public int CurrentLocation = -1;
        public string Name = "";
        public ColonistTrait Traits;
        public int Morale;
        public int Fatigue;
        /// <summary>Shift skill 1–4 (Rookie, Trained, Veteran, Expert). Landing and shuttle crew start Trained.</summary>
        public int Skill = MainGameData.ColonistSkillTrained;
        /// <summary>Personal experience earned from work. Spent at upgrade junctures.</summary>
        public int Experience;
        /// <summary>Per-colonist Upgrade Points (PK item 19, Brian t695u). Earned at every Upgrade screen, spent only on this person's training and attribute raises, carried over, and travel with them between camps.</summary>
        public int UpgradePoints;
        /// <summary>Last pad or building this colonist worked. Used to prefer them when a building is upgraded.</summary>
        public int LastWorkedTile = -1;
        public ColonistState State { get; private set; } = ColonistState.Idle;
        /// <summary>Board tile of the pad or building they work. -1 when none.</summary>
        public int JobTile = -1;
        /// <summary>Colony week they last became idle (idle longest volunteers first).</summary>
        public int IdleSinceWeek;
        public int RestWeeksLeft;
        public int SickWeeksLeft;
        public bool Hungry;
        /// <summary>Went without water this week (water is settled once per week).</summary>
        public bool Thirsty;
        public bool MissedRest;
        /// <summary>Spent this shift's day off in a Commons seat (item 14).</summary>
        public bool CommonsDayOff;
        /// <summary>Got the basic or Commons day off this shift (not resting, sick, or on the survey).</summary>
        public bool HadDayOff;
        public int HungryDaysThisWeek;
        /// <summary>Personal morale change waiting for the End Week satisfaction pass.</summary>
        public int PendingMorale;
        /// <summary>HGW-39/41: real seconds (at 1x) this builder still has to walk to their build pad (0 = there).</summary>
        public float WalkSecondsLeft;

        // Attributes (PK item 13). Rolled at arrival with type leanings; raised with Upgrade Points. 3 = neutral.
        /// <summary>Fatigue from each worked shift.</summary>
        public int Endurance = MainGameData.AttributeNeutral;
        /// <summary>How hard a bad shift hits their morale.</summary>
        public int Temperament = MainGameData.AttributeNeutral;
        /// <summary>Commons day off (high) and full shared domes (low).</summary>
        public int Sociability = MainGameData.AttributeNeutral;
        /// <summary>Who falls sick when waste piles up.</summary>
        public int Resilience = MainGameData.AttributeNeutral;
        /// <summary>Research speed while researching.</summary>
        public int Curiosity = MainGameData.AttributeNeutral;
        /// <summary>Years (gaps pass). 0 = not set yet; the landing default is used at the first skip.</summary>
        public int Age;
        /// <summary>HGW-341: continuous fractional age in Earth years (synced with Age).</summary>
        public float AgeYears;
        /// <summary>HGW-341: lineage generation (1 = Earth-born founding/settler crew, 2+ = Mars-born generations).</summary>
        public int Generation = 1;
        /// <summary>HGW-341: true for colonists born and raised on Mars.</summary>
        public bool BornOnMars;

        public int GetAttribute(ColonistAttribute a) => a switch
        {
            ColonistAttribute.Skill => Skill,
            ColonistAttribute.Endurance => Endurance,
            ColonistAttribute.Temperament => Temperament,
            ColonistAttribute.Sociability => Sociability,
            ColonistAttribute.Resilience => Resilience,
            ColonistAttribute.Curiosity => Curiosity,
            _ => MainGameData.AttributeNeutral
        };

        public void SetAttribute(ColonistAttribute a, int value)
        {
            if (a == ColonistAttribute.Skill)
            {
                Skill = Math.Clamp(value, MainGameData.ColonistSkillRookie, MainGameData.ColonistSkillExpert);
                return;
            }
            int v = Math.Clamp(value, MainGameData.AttributeMin, MainGameData.AttributeMax);
            switch (a)
            {
                case ColonistAttribute.Endurance: Endurance = v; break;
                case ColonistAttribute.Temperament: Temperament = v; break;
                case ColonistAttribute.Sociability: Sociability = v; break;
                case ColonistAttribute.Resilience: Resilience = v; break;
                case ColonistAttribute.Curiosity: Curiosity = v; break;
            }
        }

        public string FirstName
        {
            get
            {
                if (string.IsNullOrEmpty(Name)) return "?";
                int sp = Name.IndexOf(' ');
                return sp > 0 ? Name.Substring(0, sp) : Name;
            }
        }

        public bool Has(ColonistTrait trait) => (Traits & trait) != 0;

        public bool IsWorking => State == ColonistState.Building
            || State == ColonistState.Operating
            || State == ColonistState.Surveying
            || State == ColonistState.Researching
            || State == ColonistState.SuitingUp;

        /// <summary>Allowed state changes. Idle can take anything; jobs end back at Idle.</summary>
        public static bool CanTransition(ColonistState from, ColonistState to)
        {
            if (from == to) return true;
            switch (from)
            {
                case ColonistState.Idle:
                    return true;
                case ColonistState.SuitingUp:
                    return to == ColonistState.Surveying || to == ColonistState.Idle;
                case ColonistState.Surveying:
                    return to == ColonistState.Idle;
                case ColonistState.Building:
                case ColonistState.Operating:
                case ColonistState.Researching:
                    return to == ColonistState.Idle || to == ColonistState.Resting || to == ColonistState.Sick;
                case ColonistState.Resting:
                    return to == ColonistState.Idle || to == ColonistState.Sick;
                case ColonistState.Sick:
                    return to == ColonistState.Idle;
                case ColonistState.Deployed:
                    return to == ColonistState.Idle || to == ColonistState.Sick;
                case ColonistState.QrfStandby:
                    return to == ColonistState.Idle || to == ColonistState.Deployed || to == ColonistState.Sick;
            }
            return false;
        }

        public bool TrySetState(ColonistState next, int week, int jobTile = -1)
        {
            if (!CanTransition(State, next)) return false;
            if (next == ColonistState.Idle && State != ColonistState.Idle)
                IdleSinceWeek = week;
            State = next;
            JobTile = next == ColonistState.Building || next == ColonistState.Operating ? jobTile : -1;
            WalkSecondsLeft = 0f;
            return true;
        }

        /// <summary>Save load (PK item 16): put back the saved state and job as they were, no transition rules.</summary>
        /// <summary>HGW-424: marks colonist as deployed on a Mars Globe mission (absent from home camp).</summary>
        internal void SetDeployedState(int week)
        {
            State = ColonistState.Deployed;
            JobTile = -1;
            WalkSecondsLeft = 0f;
        }

        internal void RestoreStateFromSave(ColonistState state, int jobTile)
        {
            State = state;
            JobTile = state == ColonistState.Building || state == ColonistState.Operating ? jobTile : -1;
        }

        internal void ResetForNewRun(int morale, int week)
        {
            State = ColonistState.Idle;
            JobTile = -1;
            WalkSecondsLeft = 0f;
            IdleSinceWeek = week;
            Morale = morale;
            Fatigue = 0;
            RestWeeksLeft = 0;
            SickWeeksLeft = 0;
            Hungry = false;
            Thirsty = false;
            MissedRest = false;
            CommonsDayOff = false;
            HadDayOff = false;
            HungryDaysThisWeek = 0;
            PendingMorale = 0;
            Experience = 0;
            LastWorkedTile = -1;
        }
    }

    /// <summary>
    /// Colonist autonomy: named roster, job board, Survey Team volunteers, build crews,
    /// and daily needs (food, a day off, waste) settled on End Week.
    /// </summary>
    public sealed partial class MainGameColony
    {
        static readonly (string name, ColonistTrait traits)[] LandingCrew =
        {
            ("Mara Voss", ColonistTrait.Builder | ColonistTrait.Engineer),
            ("Kenji Sato", ColonistTrait.Engineer),
            ("Ava Reyes", ColonistTrait.Surveyor | ColonistTrait.Generalist),
            ("Tomas Okafor", ColonistTrait.Builder),
            ("Lena Petrova", ColonistTrait.Builder),
            ("Ruiz Delgado", ColonistTrait.Hauler | ColonistTrait.Builder),
            ("Priya Nair", ColonistTrait.Scientist),
            ("Jonah Becker", ColonistTrait.Grower),
            ("Sofia Lindqvist", ColonistTrait.Grower | ColonistTrait.Generalist),
            ("Malik Haddad", ColonistTrait.Surveyor),
            ("Hana Kim", ColonistTrait.Generalist),
            ("Owen Brandt", ColonistTrait.Hauler | ColonistTrait.Generalist),
        };

        static readonly (string name, ColonistTrait traits)[] ShuttleCrew =
        {
            ("Iris Moreau", ColonistTrait.Builder),
            ("Dev Patel", ColonistTrait.Engineer),
            ("Nadia Kowalski", ColonistTrait.Grower),
            ("Leo Santos", ColonistTrait.Surveyor),
            ("Yuki Tanaka", ColonistTrait.Scientist),
            ("Ben Adeyemi", ColonistTrait.Hauler | ColonistTrait.Generalist),
        };

        const ColonistTrait BuilderSlot = ColonistTrait.Builder | ColonistTrait.Generalist;
        static readonly ColonistTrait[] NoCrew = new ColonistTrait[0];
        static readonly ColonistTrait[] TwoBuilders = { BuilderSlot, BuilderSlot };
        /// <summary>HGW-233: a pre-assembled Ship Cargo prefab only needs 1 builder to set it down.</summary>
        static readonly ColonistTrait[] OneBuilder = { BuilderSlot };
        static readonly ColonistTrait[] ProcessorCrew = { ColonistTrait.Engineer, BuilderSlot };

        /// <summary>Named colonists. <see cref="Colonists"/> is this list's count.</summary>
        public List<MainGameColonist> Roster { get; } = CreateLandingRoster();
        public int Rations { get; private set; } = MainGameData.LandingRations;
        /// <summary>Rations packed for a Survey Team that has volunteered but not left yet.</summary>
        public int ReservedRations { get; private set; }
        public int AvailableRations => Math.Max(0, Rations - ReservedRations);
        public int WasteBacklog { get; private set; }
        /// <summary>Drinking water on hand.</summary>
        public int Water { get; private set; } = MainGameData.LandingWater;
        /// <summary>Last End Week: ice refined into water (only ice the Atmosphere Processor did not need).</summary>
        public int IceToWaterLastWeek { get; private set; }
        public int WaterMadeLastWeek { get; private set; }
        public bool HasSurveyReservation => surveyReserved;
        /// <summary>Who started a just-placed build, or why it is waiting. Empty when nothing to say.</summary>
        public string LastPlacementNote { get; private set; } = "";
        public string LastSurveyNote { get; private set; } = "";
        /// <summary>Last automatic shift hand-off line (playtest probe).</summary>
        public string LastRotationNote { get; private set; } = "";
        /// <summary>Last crew-request announcement or refusal (playtest probe).</summary>
        public string LastCrewRequestNote { get; private set; } = "";
        /// <summary>Last skill or building upgrade line (playtest probe).</summary>
        public string LastUpgradeNote { get; private set; } = "";

        ColonistTrait crewRequestTrait;
        int crewRequestArriveWeek = -1;
        string crewRequestName = "";
        int extraCrewTotal;
        readonly Dictionary<ColonistTrait, int> extraCrewByType = new();

        int wasteWeeksOver;
        int commonsFaithGain;
        int siteOrderCounter;
        int shuttleArrivals;
        bool surveyReserved;
        readonly Dictionary<int, string> siteWaitReason = new();

        public int RestSeats
        {
            get
            {
                int seats = MainGameData.CommandPostRestSeats;
                foreach (var t in Board.Tiles)
                {
                    if (t.Building != MainGameBuildingId.Commons || t.Broken || !IsPowered(t.Index)) continue;
                    seats += t.Bypassed ? CommonsSeatsFor(t) / 2 : CommonsSeatsFor(t); // jury-rigged: half
                }
                return seats;
            }
        }

        /// <summary>Better day-off seats from Urban Green Commons only (item 14). Command Post seats are not included.</summary>
        public int CommonsDayOffSeats
        {
            get
            {
                int seats = 0;
                foreach (var t in Board.Tiles)
                {
                    if (t.Building != MainGameBuildingId.Commons || t.Broken || !IsPowered(t.Index)) continue;
                    seats += t.Bypassed ? CommonsSeatsFor(t) / 2 : CommonsSeatsFor(t); // jury-rigged: half
                }
                return seats;
            }
        }

        public int WasteCapacityPerDay =>
            MainGameData.CommandPostWastePerDay + CountFinished(MainGameBuildingId.Habitat) * MainGameData.HabitatWastePerDay
            + WasteRecyclerActiveCount * MainGameData.WasteRecyclerPerDay;

        /// <summary>PK item 67: finished Waste Recyclers that are not broken and have power.</summary>
        public int WasteRecyclerActiveCount
        {
            get
            {
                int n = 0;
                foreach (var t in Board.Tiles)
                    if (t.Building == MainGameBuildingId.WasteRecycler && !t.Broken && IsPowered(t.Index)) n++;
                return n;
            }
        }

        /// <summary>PK item 67: finished Waste Recyclers that are dark or broken (not processing).</summary>
        public int WasteRecyclerOfflineCount => CountFinished(MainGameBuildingId.WasteRecycler) - WasteRecyclerActiveCount;

        int WasteRecyclerSitesCount
        {
            get
            {
                int n = 0;
                foreach (var s in Board.Sites)
                    if (s.Id == MainGameBuildingId.WasteRecycler) n++;
                return n;
            }
        }

        /// <summary>PK item 67: card badge.</summary>
        public static string WasteRecyclerBadgeText() => $"+{MainGameData.WasteRecyclerPerDay} WASTE\nper day";

        /// <summary>PK item 67: card tooltip.</summary>
        public static string WasteRecyclerCardText() =>
            $"<b>Waste Recycler</b>\nCosts <b>{MainGameData.WasteRecyclerMineralCost} Materials</b>, {MainGameData.BuildTimeText(MainGameBuildingId.WasteRecycler)}.\n"
            + $"Processes <b>+{MainGameData.WasteRecyclerPerDay} waste a day</b> while finished and powered ({MainGameData.WasteRecyclerPowerKw} kW).\n"
            + $"The Command Post handles {MainGameData.CommandPostWastePerDay} a day; each Habitat Dome adds {MainGameData.HabitatWastePerDay}.\n"
            + $"Processed waste returns water: 1 water per {MainGameData.WastePerRecycledWater} waste.\n"
            + "Place it on a lit pad; the cord crew cables it once it is finished.";

        // ── Roster ───────────────────────────────────────────────────────────────

        static List<MainGameColonist> CreateLandingRoster()
        {
            var list = new List<MainGameColonist>(MainGameData.StartColonists + MainGameData.MainGameShuttleSize);
            for (int i = 0; i < MainGameData.StartColonists; i++)
            {
                var (name, traits) = LandingCrew[i % LandingCrew.Length];
                if (i >= LandingCrew.Length) name += " " + (i / LandingCrew.Length + 1);
                list.Add(new MainGameColonist
                {
                    Id = i,
                    Name = name,
                    Traits = traits,
                    Morale = MainGameData.SatisfactionStart,
                    Skill = MainGameData.ColonistSkillTrained
                });
                RollAttributes(list[list.Count - 1]);
            }
            return list;
        }

        void ResetRosterForLanding()
        {
            Roster.Clear();
            Roster.AddRange(CreateLandingRoster());
            shuttleArrivals = 0;
            surveyReserved = false;
            siteWaitReason.Clear();
            ClearCrewRequest();
        }

        void ResetNeedsForNewRun()
        {
            Rations = MainGameData.LandingRations;
            ReservedRations = 0;
            WasteBacklog = 0;
            Water = MainGameData.LandingWater;
            ResetAlerts();
            IceToWaterLastWeek = 0;
            WaterMadeLastWeek = 0;
            wasteWeeksOver = 0;
            commonsFaithGain = 0;
            surveyReserved = false;
            siteWaitReason.Clear();
            LastPlacementNote = "";
            LastSurveyNote = "";
            LastRotationNote = "";
            LastCrewRequestNote = "";
            LastUpgradeNote = "";
            ClearUpgradeJunctures();
            ClearCrewRequest();
            foreach (var c in Roster)
                c.ResetForNewRun(Satisfaction, Week);
        }

        void AddShuttleColonists(int count)
        {
            // Newcomers arrive at the colony's current mood so the average does not jump.
            int mood = Satisfaction;
            for (int i = 0; i < count; i++)
            {
                var (name, traits) = ShuttleCrew[shuttleArrivals % ShuttleCrew.Length];
                if (shuttleArrivals >= ShuttleCrew.Length) name += " " + (shuttleArrivals / ShuttleCrew.Length + 1);
                shuttleArrivals++;
                Roster.Add(new MainGameColonist
                {
                    Id = Roster.Count,
                    Name = name,
                    Traits = traits,
                    Morale = mood,
                    IdleSinceWeek = Week,
                    Skill = MainGameData.ColonistSkillTrained
                });
                RollAttributes(Roster[Roster.Count - 1]);
            }
        }

        void SetAllMorale(int morale)
        {
            foreach (var c in Roster)
            {
                c.Morale = Math.Clamp(morale, 0, 100);
                c.PendingMorale = 0;
            }
        }

        /// <summary>Colony-wide change for everyone, plus each colonist's own pending change. Satisfaction = average morale.</summary>
        void ApplyMoraleAndRecompute(int colonyDelta)
        {
            if (Roster.Count == 0)
            {
                Satisfaction = Math.Clamp(Satisfaction + colonyDelta, 0, 100);
                return;
            }
            long sum = 0;
            foreach (var c in Roster)
            {
                int before = c.Morale;
                c.Morale = Math.Clamp(c.Morale + colonyDelta + c.PendingMorale, 0, 100);
                // Brian 2026-12-23: a hungry or thirsty colonist always loses at least 1 morale per daily settle,
                // even when day-off / "needs met" gains and temperament would otherwise hold them steady.
                if ((c.Hungry || c.Thirsty) && before > 0 && c.Morale >= before)
                    c.Morale = before - 1;
                c.PendingMorale = 0;
                sum += c.Morale;
            }
            // Brian 2026-12-23: round down, so a colony whose morale has collapsed reads 0 (and loses) instead of
            // rounding a fraction like 0.5 up to Satisfaction 1.
            Satisfaction = (int)Math.Floor(sum / (double)Roster.Count);
        }

        public int CountFinished(MainGameBuildingId id)
        {
            int n = 0;
            foreach (var t in Board.Tiles)
                if (t.Building == id && !t.Broken) n++;
            return n;
        }

        public int CountState(ColonistState state)
        {
            int n = 0;
            foreach (var c in Roster)
                if (c.State == state) n++;
            return n;
        }

        int CountCrew(int tile, ColonistState state)
        {
            int n = 0;
            foreach (var c in Roster)
                if (c.State == state && c.JobTile == tile) n++;
            return n;
        }

        public List<MainGameColonist> CrewAt(int tile, ColonistState state)
        {
            var list = new List<MainGameColonist>();
            foreach (var c in Roster)
                if (c.State == state && c.JobTile == tile) list.Add(c);
            return list;
        }

        MainGameColonist FirstCrew(int tile, ColonistState state)
        {
            foreach (var c in Roster)
                if (c.State == state && c.JobTile == tile) return c;
            return null;
        }

        static string NameList(List<MainGameColonist> people)
        {
            if (people == null || people.Count == 0) return "";
            if (people.Count == 1) return people[0].FirstName;
            if (people.Count == 2) return people[0].FirstName + " and " + people[1].FirstName;
            if (people.Count == 3)
                return people[0].FirstName + ", " + people[1].FirstName + " and " + people[2].FirstName;
            return people[0].FirstName + ", " + people[1].FirstName + ", " + people[2].FirstName
                + " and " + (people.Count - 3) + " more";
        }

        static string IsAre(List<MainGameColonist> people) => people.Count == 1 ? "is" : "are";

        // ── Job board ────────────────────────────────────────────────────────────

        static ColonistTrait[] BuildCrewFor(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.None => NoCrew,
            MainGameBuildingId.CommandPost => NoCrew,
            MainGameBuildingId.Oxygen => ProcessorCrew,
            _ => TwoBuilders
        };

        /// <summary>
        /// HGW-233 (Brian, 2026-12-19): crew for a build. A Ship Cargo drop (a pre-assembled prefab from the hold) that
        /// normally takes <see cref="TwoBuilders"/> needs only 1 builder, so a new outpost with one builder is not blocked.
        /// </summary>
        static ColonistTrait[] BuildCrewFor(MainGameBuildingId id, bool shipCargoDrop) =>
            shipCargoDrop && BuildCrewFor(id) == TwoBuilders ? OneBuilder : BuildCrewFor(id);

        /// <summary>Crew for the pad <paramref name="site"/>.</summary>
        ColonistTrait[] BuildCrewForSite(MainGameSite site) =>
            site == null ? NoCrew : BuildCrewFor(site.Id, site.ShipCargoDrop);

        /// <summary>Crew size a build needs (0 for instant pads).</summary>
        public static int BuildCrewSize(MainGameBuildingId id) => BuildCrewFor(id).Length;

        /// <summary>HGW-233: crew size for the pad <paramref name="site"/> (1 for a Ship Cargo drop).</summary>
        public int BuildCrewSizeForSite(MainGameSite site) => BuildCrewForSite(site).Length;

        /// <summary>HGW-233: crew size the next placement of <paramref name="id"/> needs (1 if it comes from Ship Cargo).</summary>
        public int BuildCrewSizeForPlacement(MainGameBuildingId id) => BuildCrewFor(id, IsShipCargoDropNow(id)).Length;

        /// <summary>HGW-233: placing <paramref name="id"/> now deploys a pre-assembled Ship Cargo prefab from the hold.</summary>
        public bool IsShipCargoDropNow(MainGameBuildingId id)
        {
            if (id == MainGameBuildingId.Kilopower) return KilopowerInCargo; // every Kilopower comes out of the hold
            return ShipCargoLeft(id) > 0;
        }

        /// <summary>
        /// HGW-233 (Brian, 2026-12-19): emergency survival builds — food, water and power. Unhappy colonists
        /// (morale under <see cref="MainGameData.WorkThreshold"/>) still build these, so a starving colony can build its way out.
        /// </summary>
        public static bool IsEmergencySurvivalBuild(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Greenhouse => true,  // food
            MainGameBuildingId.OutdoorFarm => true, // food (HGW-340)
            MainGameBuildingId.Hydroponics => true, // food (HGW-423)
            MainGameBuildingId.Aquifer => true,     // water
            MainGameBuildingId.Solar => true,       // power
            MainGameBuildingId.WindTurbine => true, // power
            MainGameBuildingId.Kilopower => true,   // power
            MainGameBuildingId.SmallReactor => true,
            MainGameBuildingId.ColonyReactor => true,
            _ => false
        };

        /// <summary>HGW-233: an emergency survival pad keeps advancing while colony Satisfaction is under the work threshold.</summary>
        public bool SiteWorksDuringStrike(MainGameSite site) => site != null && IsEmergencySurvivalBuild(site.Id);

        /// <summary>Shift worker a finished building wants. Only the Greenhouse's output depends on it.</summary>
        public static ColonistTrait OperatorFor(MainGameBuildingId id) => id switch
        {
            MainGameBuildingId.Oxygen => ColonistTrait.Engineer,
            MainGameBuildingId.Greenhouse => ColonistTrait.Grower | ColonistTrait.Generalist,
            MainGameBuildingId.OutdoorFarm => ColonistTrait.Grower | ColonistTrait.Generalist,
            MainGameBuildingId.Hydroponics => ColonistTrait.Grower | ColonistTrait.Generalist,
            MainGameBuildingId.RegolithProcessor => RegolithOperator,
            MainGameBuildingId.Co2Collector => Co2Operator,
            MainGameBuildingId.ScienceLab => LabOperator,
            MainGameBuildingId.SabatierPlant => SabatierOperator,
            MainGameBuildingId.WaterPump => ColonistTrait.Engineer | ColonistTrait.Generalist,
            _ => ColonistTrait.None
        };

        static int TraitCount(ColonistTrait t)
        {
            int v = (int)t, n = 0;
            while (v != 0) { n += v & 1; v >>= 1; }
            return n;
        }

        static ColonistTrait PrimaryTrait(ColonistTrait slot)
        {
            int v = (int)slot;
            return (ColonistTrait)(v & -v);
        }

        /// <summary>Idle, and willing (morale at the work threshold or above).</summary>
        static bool CanTakeNewJob(MainGameColonist c) => CanTakeNewJob(c, false);

        /// <summary>
        /// Idle, and willing (morale at the work threshold or above). HGW-233: <paramref name="emergency"/> lets an idle
        /// but unhappy colonist take an emergency survival build (food, water, power). Only Idle people qualify, so Sick,
        /// Resting, Surveying, SuitingUp and busy colonists are still skipped.
        /// </summary>
        static bool CanTakeNewJob(MainGameColonist c, bool emergency) =>
            c.State == ColonistState.Idle && (emergency || c.Morale >= MainGameData.WorkThreshold);

        static bool BetterFit(MainGameColonist a, MainGameColonist b, ColonistTrait slot)
        {
            var primary = PrimaryTrait(slot);
            bool ap = a.Has(primary), bp = b.Has(primary);
            if (ap != bp) return ap;
            int at = TraitCount(a.Traits), bt = TraitCount(b.Traits);
            if (at != bt) return at < bt; // keep multi-skilled people free for other jobs
            if (a.IdleSinceWeek != b.IdleSinceWeek) return a.IdleSinceWeek < b.IdleSinceWeek;
            return a.Id < b.Id;
        }

        /// <summary>
        /// Fallback for construction crews when all matching specialists (such as Engineers) are sitting on finished
        /// non-Greenhouse operating shifts whose output does not depend on an operator. They step out to build and
        /// return to Operating once the site finishes.
        /// </summary>
        MainGameColonist PickFromNonCriticalShift(ColonistTrait slot, List<MainGameColonist> exclude, bool emergency = false)
        {
            MainGameColonist best = null;
            foreach (var c in Roster)
            {
                if (c.State != ColonistState.Operating || IsHydroRackOperator(c)) continue;
                if (!(emergency || c.Morale >= MainGameData.WorkThreshold)) continue;
                if ((c.Traits & slot) == 0) continue;
                if (exclude != null && exclude.Contains(c)) continue;
                if (c.JobTile < 0 || c.JobTile >= Board.Tiles.Count) continue;
                if (Board.At(c.JobTile).Building == MainGameBuildingId.Greenhouse) continue;
                if (best == null || BetterFit(c, best, slot)) best = c;
            }
            return best;
        }

        MainGameColonist PickFor(ColonistTrait slot, List<MainGameColonist> exclude, bool emergency = false)
        {
            MainGameColonist best = null;
            foreach (var c in Roster)
            {
                if (!CanTakeNewJob(c, emergency) || (c.Traits & slot) == 0) continue;
                if (exclude != null && exclude.Contains(c)) continue;
                if (best == null || BetterFit(c, best, slot)) best = c;
            }
            return best;
        }

        /// <summary>A build pad with a full crew advances. Instant pads need no crew.</summary>
        public bool SiteCrewAssigned(MainGameSite site)
        {
            if (site == null) return false;
            var slots = BuildCrewForSite(site);
            if (slots.Length == 0) return true;
            return CountCrew(site.Tile, ColonistState.Building) >= slots.Length;
        }

        /// <summary>"2 free builders" / "a free Engineer and 1 free builder" for a waiting pad, or "".</summary>
        public string SiteWaitingFor(int tile) =>
            siteWaitReason.TryGetValue(tile, out string w) ? w : "";

        static string DescribeOpenSlots(List<ColonistTrait> open)
        {
            int eng = 0, other = 0;
            foreach (var s in open)
            {
                if (s == ColonistTrait.Engineer) eng++;
                else other++;
            }
            var parts = new List<string>(2);
            if (eng > 0) parts.Add(eng == 1 ? "a free Engineer" : eng + " free Engineers");
            if (other > 0) parts.Add(other == 1 ? "1 free builder" : other + " free builders");
            return string.Join(" and ", parts);
        }

        /// <summary>"; Tomas and Lena refuse (morale under 40)" when idle people with the skill won't work.</summary>
        string RefusersFor(ColonistTrait slot, List<MainGameColonist> exclude, bool emergency = false)
        {
            if (emergency) return ""; // HGW-233: unhappy idle crew still take emergency survival builds
            var refusing = new List<MainGameColonist>();
            foreach (var c in Roster)
            {
                if (c.State != ColonistState.Idle || (c.Traits & slot) == 0) continue;
                if (exclude != null && exclude.Contains(c)) continue;
                if (c.Morale < MainGameData.WorkThreshold) refusing.Add(c);
            }
            if (refusing.Count == 0) return "";
            return $"; {NameList(refusing)} refuse{(refusing.Count == 1 ? "s" : "")} (morale under {MainGameData.WorkThreshold})";
        }

        bool TryCrewSite(MainGameSite site, List<string> log)
        {
            var slots = BuildCrewForSite(site);
            bool emergency = IsEmergencySurvivalBuild(site.Id); // HGW-233
            if (slots.Length == 0)
            {
                siteWaitReason.Remove(site.Tile);
                return true;
            }

            // Slots the people already on this pad cover.
            var open = new List<ColonistTrait>(slots);
            bool hadCrew = false;
            foreach (var c in Roster)
            {
                if (c.State != ColonistState.Building || c.JobTile != site.Tile) continue;
                hadCrew = true;
                int match = -1;
                for (int i = 0; i < open.Count; i++)
                {
                    if ((c.Traits & open[i]) == 0) continue;
                    if (match < 0 || TraitCount(open[i]) < TraitCount(open[match])) match = i;
                }
                if (match >= 0) open.RemoveAt(match);
                else if (open.Count > 0) open.RemoveAt(open.Count - 1);
            }
            if (open.Count == 0)
            {
                siteWaitReason.Remove(site.Tile);
                return true;
            }

            // Rare skills first (Engineer before builder slots). All or nothing.
            open.Sort((x, y) => TraitCount(x).CompareTo(TraitCount(y)));
            var picked = new List<MainGameColonist>(open.Count);
            foreach (var slot in open)
            {
                var c = PickFor(slot, picked, emergency) ?? PickFromNonCriticalShift(slot, picked, emergency)
                    ?? PickSubstitute(picked, emergency); // Brian 2026-12-20: any idle colonist can build, slowly
                if (c == null)
                {
                    siteWaitReason[site.Tile] = $"{open.Count} more crew (any idle colonist can help, at 25% speed)"
                        + RefusersFor(~ColonistTrait.None, picked, emergency);
                    return false;
                }
                picked.Add(c);
            }
            bool walking = false;
            foreach (var c in picked)
            {
                if (c.State == ColonistState.Operating) c.TrySetState(ColonistState.Idle, Week);
                c.TrySetState(ColonistState.Building, Week, site.Tile);
                StampBuilderArrival(c, site.Tile);
                if (c.WalkSecondsLeft > 0f) walking = true;
            }
            siteWaitReason.Remove(site.Tile);
            string name = MainGameData.Get(site.Id).DisplayName;
            log?.Add(hadCrew
                ? $"{NameList(picked)} joined the {name} crew."
                : walking ? $"{NameList(picked)} set out for the {name}." : $"{NameList(picked)} started the {name}.");
            return true;
        }

        void StaffOperators(MainGameBuildingId id)
        {
            var slot = OperatorFor(id);
            if (slot == ColonistTrait.None) return;
            foreach (var t in Board.Tiles)
            {
                if (t.Building != id || t.Broken) continue;
                if (CountCrew(t.Index, ColonistState.Operating) > 0) continue;
                var c = PickFor(slot, null);
                if (c == null && id == MainGameBuildingId.Greenhouse)
                    c = PickFor(~ColonistTrait.None, null);
                // Brian 2026-12-20: any idle colonist can run a shift nobody qualified is free for, slowly.
                if (c == null) c = PickSubstitute(null);
                if (c == null) continue;
                c.TrySetState(ColonistState.Operating, Week, t.Index);
            }
        }

        int UnstaffedOperatorPosts(MainGameBuildingId id)
        {
            int n = 0;
            foreach (var t in Board.Tiles)
            {
                if (t.Building != id || t.Broken) continue;
                if (CountCrew(t.Index, ColonistState.Operating) == 0) n++;
            }
            return n;
        }

        void ReleaseStaleJobs()
        {
            foreach (var c in Roster)
            {
                switch (c.State)
                {
                    case ColonistState.Building:
                        if (IsHydroRackBuilder(c) || IsCableCrew(c)) break;
                        if (c.JobTile < 0 || !(SiteOnTile(c.JobTile) || RepairOnTile(c.JobTile)))
                            c.TrySetState(ColonistState.Idle, Week);
                        break;
                    case ColonistState.Operating:
                        if (IsHydroRackOperator(c)) break;
                        if (c.JobTile < 0 || c.JobTile >= Board.Tiles.Count)
                        {
                            c.TrySetState(ColonistState.Idle, Week);
                            break;
                        }
                        var tile = Board.At(c.JobTile);
                        if (tile.Broken || OperatorFor(tile.Building) == ColonistTrait.None)
                            c.TrySetState(ColonistState.Idle, Week);
                        break;
                    case ColonistState.Researching:
                        if (Research == null || Research.Active == MainGameResearchId.None)
                            c.TrySetState(ColonistState.Idle, Week);
                        break;
                }
            }
        }

        /// <summary>
        /// Idle colonists claim jobs by priority: life support already running (Atmosphere Processor shift,
        /// Greenhouse shift), then the player's latest build order, then other construction, then research.
        /// Working colonists are never pulled off a job.
        /// </summary>
        public void AssignJobs(List<string> log)
        {
            ReleaseStaleJobs();
            PromoteQualifiedOverSubstitutes(); // Brian 2026-12-20: qualified colonists stay preferred
            StaffOperators(MainGameBuildingId.Oxygen);
            StaffOperators(MainGameBuildingId.Greenhouse);
            StaffOperators(MainGameBuildingId.OutdoorFarm);
            StaffOperators(MainGameBuildingId.Hydroponics);
            StaffOperators(MainGameBuildingId.WaterPump);
            StaffHydroRack();
            TryCrewHydroFit(log);
            // Card hazards: a broken building gets a free Engineer or Builder before new construction.
            CrewRepairs();

            if (Board.Sites.Count > 0)
            {
                // Latest order first; equal orders keep board order.
                var order = new List<MainGameSite>(Board.Sites);
                for (int i = 1; i < order.Count; i++)
                {
                    var s = order[i];
                    int j = i - 1;
                    while (j >= 0 && order[j].Order < s.Order)
                    {
                        order[j + 1] = order[j];
                        j--;
                    }
                    order[j + 1] = s;
                }
                foreach (var s in order)
                    TryCrewSite(s, log);
            }

            // PK 33: a paid Connect Power line takes builders after the pads, so builds are not starved.
            TryCrewCableJob(log);

            // PK 25 (a): Regolith Processor shifts come after construction crews, so builds are not starved.
            StaffOperators(MainGameBuildingId.RegolithProcessor);
            // PK 25 (b): CO2 Collector shifts after the Regolith Processors.
            StaffOperators(MainGameBuildingId.Co2Collector);
            // PK 26: the Sabatier Plant, then a Scientist at each lab while a project runs.
            StaffOperators(MainGameBuildingId.SabatierPlant);
            if (Research != null && Research.Active != MainGameResearchId.None)
                StaffOperators(MainGameBuildingId.ScienceLab);

            if (Research != null && Research.Active != MainGameResearchId.None
                && CountState(ColonistState.Researching) == 0)
            {
                var sci = PickFor(ColonistTrait.Scientist, null)
                    ?? PickSubstitute(null); // Brian 2026-12-20: any idle colonist can research, slowly
                sci?.TrySetState(ColonistState.Researching, Week);
            }
        }

        /// <summary>Preview gate: refuse only when no one in the colony could ever staff this job.</summary>
        bool CanEverStaff(MainGameBuildingId id, out string reason)
        {
            reason = "";
            string name = MainGameData.Get(id).DisplayName;
            var slots = new List<ColonistTrait>(BuildCrewFor(id, IsShipCargoDropNow(id))); // HGW-233: Ship Cargo drops need 1 builder
            if (slots.Count > 0 && Roster.Count < slots.Count)
            {
                string verb0 = name.EndsWith("s") ? "need" : "needs";
                reason = $"{name} {verb0} {slots.Count} crew — only {Roster.Count} here.";
                return false;
            }

            if (id == MainGameBuildingId.Greenhouse && Roster.Count == 0)
            {
                reason = $"No one is here to run a {name}.";
                return false;
            }
            return true;
        }

        string CrewNoteForNewSite(int tile, MainGameBuildingId id)
        {
            AssignJobs(null);
            MainGameSite site = null;
            foreach (var s in Board.Sites)
                if (s.Tile == tile) { site = s; break; }
            if (site == null) return "";
            string name = MainGameData.Get(id).DisplayName;
            if (SiteCrewAssigned(site))
                return SiteCrewOnSiteNow(site)
                    ? $"{NameList(CrewAt(tile, ColonistState.Building))} started the {name}."
                    : $"{NameList(CrewAt(tile, ColonistState.Building))} heading out to the {name}.";
            if (!ColonistsWorking && !IsEmergencySurvivalBuild(id)) // HGW-233: survival builds go ahead during a strike
                return $"{name} placed — the crew is stopped until Satisfaction reaches {MainGameData.WorkThreshold}.";
            string need = SiteWaitingFor(tile);
            return string.IsNullOrEmpty(need)
                ? $"{name} placed — waiting for a crew."
                : $"{name} placed — waiting for {need}.";
        }

        // ── Survey Team volunteers ────────────────────────────────────────────────

        static double VolunteerScore(MainGameColonist c)
        {
            double s = 0;
            if (c.Has(ColonistTrait.Surveyor)) s += 3;
            if (c.Has(ColonistTrait.Generalist)) s += 1;
            s += c.Morale / 20.0;
            s -= c.Fatigue / 25.0;
            if (c.MissedRest) s -= 1;
            return s;
        }

        static int CompareVolunteers(MainGameColonist a, MainGameColonist b)
        {
            int byScore = VolunteerScore(b).CompareTo(VolunteerScore(a));
            if (byScore != 0) return byScore;
            if (a.IdleSinceWeek != b.IdleSinceWeek) return a.IdleSinceWeek.CompareTo(b.IdleSinceWeek);
            return a.Id.CompareTo(b.Id);
        }

        /// <summary>
        /// True when a Survey Team card would be refused, with the same <paramref name="why"/>
        /// the card would show. Does not change colony state (safe for HUD hints).
        /// </summary>
        public bool TryExplainSurveyTeamBlock(int missionDays, out string why) =>
            !CollectSurveyVolunteers(missionDays, out why, out _, out _);

        public bool TryReserveSurveyTeam(int missionDays, out string why)
        {
            ReleaseSurveyTeam();
            ReleaseStaleJobs();
            if (!CollectSurveyVolunteers(missionDays, out why, out var eligible, out int rations))
                return false;
            int team = MainGameData.SurveyTeamSize;
            eligible.Sort(CompareVolunteers);
            // Fix #6: idle volunteers go before operators who stepped off a shift.
            eligible = eligible.OrderBy(c => c.State == ColonistState.Operating ? 1 : 0).ToList(); // stable: keeps the score order inside each group
            var chosen = eligible.GetRange(0, team);
            foreach (var c in chosen)
            {
                // Fix #6: an outpost operator who volunteered steps off the shift first (Operating cannot go straight to SuitingUp).
                if (c.State == ColonistState.Operating)
                    c.TrySetState(ColonistState.Idle, Week);
                c.TrySetState(ColonistState.SuitingUp, Week);
            }
            ReservedRations = rations;
            surveyReserved = true;
            LastSurveyNote = $"{NameList(chosen)} volunteered for the Survey Team.";
            why = "";
            return true;
        }

        bool CollectSurveyVolunteers(int missionDays, out string why, out List<MainGameColonist> eligible, out int rations)
        {
            why = "";
            rations = 0;
            eligible = new List<MainGameColonist>();
            // Survey Team 6-ration fix (2026-12-21): surveys are 8-hour real-time EVA sorties (SurveyEvaSuitHours = 8),
            // so the team packs one shift of food, not the old 3-day chunk. missionDays is kept for callers only.
            _ = missionDays;
            int team = MainGameData.SurveyTeamSize;

            var hungry = new List<MainGameColonist>();
            var thirsty = new List<MainGameColonist>();
            var tired = new List<MainGameColonist>();
            var unhappy = new List<MainGameColonist>();
            int idle = 0;
            foreach (var c in Roster)
            {
                if (c.State != ColonistState.Idle) continue; // busy, resting, sick
                idle++;
                if (c.Thirsty) { thirsty.Add(c); continue; }
                if (c.Hungry) { hungry.Add(c); continue; }
                if (c.Fatigue >= MainGameData.FatigueRestThreshold) { tired.Add(c); continue; }
                if (c.Morale < MainGameData.WorkThreshold) { unhappy.Add(c); continue; }
                eligible.Add(c);
            }

            // The last free Engineer stays for an Atmosphere Processor that has no one on shift.
            var held = new List<MainGameColonist>();
            int unstaffed = UnstaffedOperatorPosts(MainGameBuildingId.Oxygen);
            if (unstaffed > 0)
            {
                int freeEngineers = 0;
                foreach (var c in eligible)
                    if (c.Has(ColonistTrait.Engineer)) freeEngineers++;
                if (freeEngineers <= unstaffed)
                {
                    for (int i = eligible.Count - 1; i >= 0; i--)
                    {
                        if (!eligible[i].Has(ColonistTrait.Engineer)) continue;
                        held.Add(eligible[i]);
                        eligible.RemoveAt(i);
                    }
                }
            }

            // Fix #6 (2026-12-19): a small outpost crew is mostly on shift (Tharsis: 3 crew, the Grower on the Solar
            // Greenhouse and the Scientist on the Hydroponics Rack, only the Builder idle), so the Survey Team card was
            // refused with "needs 2 volunteers — only Noor is free" and the team could never be sent. At an outpost, when
            // fewer than 2 idle colonists can go, healthy colonists on an operating shift step off their post to volunteer
            // (idle volunteers are still picked first). Builders on a site, resting and sick crew still stay put.
            if (eligible.Count < team && ActiveCampIndex != 0)
            {
                foreach (var c in Roster)
                {
                    if (c.State != ColonistState.Operating) continue;
                    if (c.Thirsty || c.Hungry) continue;
                    if (c.Fatigue >= MainGameData.FatigueRestThreshold) continue;
                    if (c.Morale < MainGameData.WorkThreshold) continue;
                    eligible.Add(c);
                }
            }

            if (eligible.Count < team)
            {
                if (held.Count > 0 && eligible.Count + held.Count >= team)
                    why = $"{held[0].FirstName} is the last free Engineer for the Atmosphere Processor — the survey would leave it unstaffed.";
                else if (idle == 0)
                    why = $"No one can volunteer — all {Roster.Count} colonists are busy, resting, or sick.";
                else if (eligible.Count == 1)
                    why = $"Survey Team needs {team} volunteers — only {eligible[0].FirstName} is free.";
                else if (hungry.Count > 0)
                    why = $"No volunteers — {NameList(hungry)} {IsAre(hungry)} hungry. {HungerFix()}";
                else if (thirsty.Count > 0)
                    why = $"No volunteers — {NameList(thirsty)} {IsAre(thirsty)} thirsty. Free up ice for water first.";
                else if (tired.Count > 0)
                    why = $"No volunteers — {NameList(tired)} {IsAre(tired)} too tired. They rest when a bed is free.";
                else if (unhappy.Count > 0)
                    why = $"No one will go — morale is under {MainGameData.WorkThreshold}. Raise Satisfaction first.";
                else
                    why = $"Survey Team needs {team} volunteers — no one is free.";
                return false;
            }

            rations = team * MainGameData.RationsPerColonistPerDay;
            if (AvailableRations < rations)
            {
                why = $"Survey Team needs {rations} rations for {team} people on an 8-hour survey shift — you have {AvailableRations}.";
                return false;
            }

            return true;
        }

        /// <summary>Search started: volunteers head out and their packed rations are spent. Never blocks the search.</summary>
        public void BeginReservedSurvey(int missionDays)
        {
            if (!surveyReserved && !TryReserveSurveyTeam(missionDays, out _))
                return;
            foreach (var c in Roster)
                if (c.State == ColonistState.SuitingUp)
                    c.TrySetState(ColonistState.Surveying, Week);
            Rations = Math.Max(0, Rations - ReservedRations);
            ReservedRations = 0;
        }

        /// <summary>Search finished or the pick was cancelled: the team is free again (unspent rations return).</summary>
        public void ReleaseSurveyTeam()
        {
            foreach (var c in Roster)
            {
                if (c.State == ColonistState.SuitingUp || c.State == ColonistState.Surveying)
                    c.TrySetState(ColonistState.Idle, Week);
            }
            ReservedRations = 0;
            surveyReserved = false;
        }

        public List<MainGameColonist> SurveyTeam()
        {
            var list = new List<MainGameColonist>(MainGameData.SurveyTeamSize);
            foreach (var c in Roster)
                if (c.State == ColonistState.SuitingUp || c.State == ColonistState.Surveying) list.Add(c);
            return list;
        }

        // ── Daily needs (counted per colony day, settled on End Week) ─────────────

        /// <summary>One colony day of eating (one ration each; the hungriest eat first when short) and waste.</summary>
        void EatAndWasteDay(List<MainGameColonist> order, ref int wasteProcessed, ref int daysOverWaste)
        {
            int eatPerDay = MainGameData.RationsPerColonistPerDay;
            int wasteCap = WasteCapacityPerDay;
            if (AvailableRations < Roster.Count * eatPerDay)
            {
                // Short day: whoever has gone hungriest eats first.
                order.Sort((a, b) => a.HungryDaysThisWeek != b.HungryDaysThisWeek
                    ? b.HungryDaysThisWeek.CompareTo(a.HungryDaysThisWeek)
                    : a.Id.CompareTo(b.Id));
            }
            foreach (var c in order)
            {
                if (AvailableRations >= eatPerDay) Rations -= eatPerDay;
                else c.HungryDaysThisWeek++;
            }

            int wasteToday = WasteBacklog + Roster.Count * MainGameData.WastePerColonistPerDay;
            wasteProcessed += Math.Min(wasteCap, wasteToday);
            WasteBacklog = Math.Max(0, wasteToday - wasteCap);
            if (WasteBacklog > MainGameData.WasteStorage) daysOverWaste++;
        }

        void SettleNeeds(List<string> log, bool crewWorking)
        {
            if (Roster.Count == 0) return;
            CreditExperience();
            int days = (int)MainGameColonyTime.DaysPerWeek;
            foreach (var c in Roster)
            {
                if (!RealtimeClock) c.HungryDaysThisWeek = 0; // real-time mode: counted day by day, reset when the week rolls
                c.MissedRest = false;
                c.CommonsDayOff = false;
                c.HadDayOff = false;
            }

            // Food: Greenhouse harvest (needs someone on shift), then one ration per colonist per day.
            // A Greenhouse finished this week gets a free Grower before the harvest is counted.
            StaffOperators(MainGameBuildingId.Greenhouse);
            int made = 0;
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.Greenhouse || t.Broken) continue;
                if (!IsPowered(t.Index)) { log.Add("Solar Greenhouse unpowered — Connect Power to it."); continue; }
                var op = FirstCrew(t.Index, ColonistState.Operating);
                if (op == null)
                {
                    log.Add("Solar Greenhouse idle — no Grower on shift.");
                    continue;
                }
                if (!crewWorking) continue;
                made += SliceF("gh:" + t.Index, GreenhouseYieldFor(op, t.UpgradeTier) * GreenhouseCoverSpeed(op, t.Index) * BypassOutputFactor(t) * EraOutputMultiplier(t) * ColdCampOutputFactor(t.Index)); // jury-rigged: half; HGW-423 cold freeze
            }
            if (made > 0)
            {
                Rations += made;
                RationsMadeThisWeek += made;
                log.Add($"+{made} rations from the Greenhouse.");
            }
            // HGW-340: Open-air Outdoor Farm harvest (no power needed; requires viable outdoor conditions).
            StaffOperators(MainGameBuildingId.OutdoorFarm);
            int farmMade = 0;
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.OutdoorFarm || t.Broken) continue;
                if (!OutdoorFarmViable) { log.Add("Outdoor Farm dormant — needs outdoor plants, clean soil and liquid water."); continue; }
                var op = FirstCrew(t.Index, ColonistState.Operating);
                if (op == null)
                {
                    log.Add("Outdoor Farm idle — no Grower on shift.");
                    continue;
                }
                if (!crewWorking) continue;
                farmMade += SliceF("farm:" + t.Index, OutdoorFarmYieldFor(op, t.UpgradeTier) * GreenhouseCoverSpeed(op, t.Index) * BypassOutputFactor(t) * EraOutputMultiplier(t));
            }
            if (farmMade > 0)
            {
                Rations += farmMade;
                RationsMadeThisWeek += farmMade;
                log.Add($"+{farmMade} rations from the Outdoor Farm.");
            }
            // HGW-423: Standalone Hydroponics building harvest (recirculating LED bays; needs power, water, Grower).
            StaffOperators(MainGameBuildingId.Hydroponics);
            int hydroBldgMade = 0;
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.Hydroponics || t.Broken) continue;
                if (!IsPowered(t.Index)) { log.Add("Hydroponics unpowered — Connect Power to it."); continue; }
                var op = FirstCrew(t.Index, ColonistState.Operating);
                if (op == null) { log.Add("Hydroponics idle — no Grower on shift."); continue; }
                if (!crewWorking) continue;
                int wNeed = Slice("hydrob:w:" + t.Index, MainGameData.HydroponicsWaterPerWeek);
                if (wNeed > 0 && Water < wNeed) { log.Add("Hydroponics stalled — no water."); continue; }
                if (wNeed > 0) Water -= wNeed;
                hydroBldgMade += SliceF("hydrob:" + t.Index, HydroponicsBuildingYieldFor(op, t.UpgradeTier) * GreenhouseCoverSpeed(op, t.Index) * BypassOutputFactor(t) * EraOutputMultiplier(t) * ColdCampOutputFactor(t.Index));
            }
            if (hydroBldgMade > 0)
            {
                Rations += hydroBldgMade;
                RationsMadeThisWeek += hydroBldgMade;
                log.Add($"+{hydroBldgMade} rations from Hydroponics.");
            }
            HarvestHydroRack(log, crewWorking);

            int eatPerDay = MainGameData.RationsPerColonistPerDay;
            int daysOverWaste = 0;
            int wasteProcessed = 0;
            var order = new List<MainGameColonist>(Roster);
            if (RealtimeClock)
            {
                // PK item 37: eaten and wasted at each midnight already.
                wasteProcessed = rtWasteForWeek;
                daysOverWaste = rtOverWasteForWeek;
            }
            else
                for (int d = 0; d < days; d++)
                    EatAndWasteDay(order, ref wasteProcessed, ref daysOverWaste);

            int hungryPeople = 0, worstDays = 0;
            foreach (var c in Roster)
            {
                c.Hungry = c.HungryDaysThisWeek > 0;
                if (!c.Hungry) continue;
                hungryPeople++;
                worstDays = Math.Max(worstDays, c.HungryDaysThisWeek);
                c.PendingMorale -= MainGameData.HungryMoraleLossPerDay * c.HungryDaysThisWeek;
            }
            int weekNeed = Math.Max(1, Roster.Count * eatPerDay * days);
            if (hungryPeople > 0)
            {
                log.Add($"Food short — {hungryPeople} colonist{(hungryPeople == 1 ? "" : "s")} went hungry up to {worstDays} day{(worstDays == 1 ? "" : "s")}.");
                MainGameRadioChatter.OnLowFood(this);
            }
            else if (AvailableRations < weekNeed * 2 && ForecastFoodYield() < weekNeed)
            {
                float weeks = AvailableRations / (float)weekNeed;
                log.Add($"Rations low — {AvailableRations} left, about {weeks * 7f:0.#} days.");
                MainGameRadioChatter.OnLowFood(this);
            }

            SettleWater(log, wasteProcessed);

            // Item 14: everyone gets a basic day off from shift 1 (no seat limit, no skip penalty).
            // Urban Green Commons seats (not the locked Command Post 12) are the better day off.
            commonsFaithGain = 0;
            var needers = new List<MainGameColonist>();
            foreach (var c in Roster)
            {
                if (c.State == ColonistState.Resting || c.State == ColonistState.Sick
                    || c.State == ColonistState.Surveying || c.State == ColonistState.SuitingUp)
                    continue;
                needers.Add(c);
                c.HadDayOff = true;
                c.PendingMorale += Slice("dayoff:" + c.Id, MainGameData.DayOffMoraleGain);
            }
            int commonsSeats = CommonsDayOffSeats;
            if (commonsSeats > 0 && needers.Count > 0)
            {
                needers.Sort((a, b) => a.Fatigue != b.Fatigue ? b.Fatigue.CompareTo(a.Fatigue) : a.Id.CompareTo(b.Id));
                int used = Math.Min(commonsSeats, needers.Count);
                int extra = MainGameData.CommonsDayOffMoraleGain - MainGameData.DayOffMoraleGain;
                for (int i = 0; i < used; i++)
                {
                    needers[i].CommonsDayOff = true;
                    needers[i].PendingMorale += Slice("commons:" + needers[i].Id, extra);
                }
                if (used > 0)
                {
                    commonsFaithGain = MainGameData.CommonsFaithGain;
                    log.Add(RealtimeClock ? "The Commons filled up — Faith is rising." : "The Commons filled this week — Faith +1.");
                }
            }

            // Waste over storage hurts everyone, and a long backlog makes someone sick.
            if (daysOverWaste > 0)
            {
                foreach (var c in Roster)
                    c.PendingMorale -= MainGameData.WasteMoraleLossPerDay * daysOverWaste;
                wasteWeeksOver++;
                log.Add($"Waste backlog {WasteBacklog}/{MainGameData.WasteStorage} — morale falling.");
            }
            else
            {
                wasteWeeksOver = 0;
            }

            // Tired shift workers hand off before this week's fatigue is added (Brian t612u / t614u).
            RotateShifts(log);

            // Fatigue and the end of rest / sick weeks.
            foreach (var c in Roster)
            {
                switch (c.State)
                {
                    case ColonistState.Resting:
                        c.Fatigue -= Slice("fat:" + c.Id, MainGameData.RestFatigueRecovery);
                        c.RestWeeksLeft--;
                        if (c.RestWeeksLeft <= 0) c.TrySetState(ColonistState.Idle, Week);
                        break;
                    case ColonistState.Sick:
                        if (geoscapeSettling) break; // AdvanceGeoscapeSickness already counts sick recovery on Globe time
                        c.SickWeeksLeft -= 1 + MedicalAutoHealBonusCycles();
                        if (c.SickWeeksLeft <= 0) { c.SickWeeksLeft = 0; c.TrySetState(ColonistState.Idle, Week); }
                        break;
                    case ColonistState.Idle:
                        if (!c.HadDayOff) c.Fatigue -= Slice("fat:" + c.Id, MainGameData.IdleFatigueRecoveryPerWeek);
                        break;
                    default:
                        if (crewWorking) c.Fatigue += Slice("fat:" + c.Id, ShiftFatigueFor(c));
                        break;
                }
                c.Fatigue += MainGameData.HungryFatiguePerDay * c.HungryDaysThisWeek;
                if (c.Thirsty) c.Fatigue += Slice("fat:" + c.Id, MainGameData.ThirstyFatigue);
                if (c.HadDayOff)
                    c.Fatigue -= Slice("fat:" + c.Id, c.CommonsDayOff
                        ? MainGameData.DayOffFatigueRecovery * 2
                        : MainGameData.DayOffFatigueRecovery);
                c.Fatigue = Math.Clamp(c.Fatigue, 0, 100);
            }

            int sickThreshold = CycleCount(MainGameData.WasteSickWeeks);
            int wasteCycleStep = MedicalTechTier() >= 1 ? DaysPerOldWeek * 2 : DaysPerOldWeek;
            bool sickDue = !MedicalPreventsMajorOutbreaks
                && wasteWeeksOver >= sickThreshold
                && (!RealtimeClock || (wasteWeeksOver - sickThreshold) % wasteCycleStep == 0)
                && !IsSicknessSuppressedAt(ActiveCampIndex)
                && !(TerraformChapterActive && (IsWanderingMonsterPeaceActive || IsTransientPowerDipProtected() || CountSitesOf(MainGameBuildingId.WasteRecycler) > 0));
            if (sickDue)
            {
                MainGameColonist pick = null;
                foreach (var c in Roster)
                {
                    if (c.State == ColonistState.Sick || c.State == ColonistState.Surveying
                        || c.State == ColonistState.SuitingUp)
                        continue;
                    if (pick == null) { pick = c; continue; }
                    // Resilience (item 13): sturdier colonists are less likely to be the one who falls sick.
                    int cm = c.Morale + c.PendingMorale + ResilienceSickBias(c),
                        pm = pick.Morale + pick.PendingMorale + ResilienceSickBias(pick);
                    if (cm != pm) { if (cm < pm) pick = c; continue; }
                    if (c.Fatigue != pick.Fatigue) { if (c.Fatigue > pick.Fatigue) pick = c; continue; }
                }
                if (pick != null && pick.TrySetState(ColonistState.Sick, Week))
                {
                    pick.SickWeeksLeft = ApplyMedicalSicknessDuration(CycleCount(1));
                    log.Add($"{pick.FirstName} is sick — waste piled up for {CycleDays(wasteWeeksOver)} days.");
                }
            }

            // Worn-out colonists rest a week when a bed or lander bunk is free. Builders and survey crews finish first.
            int freeBeds = TotalBeds() + MainGameData.CommandPostRestBunks - CountState(ColonistState.Resting);
            var tiredOut = new List<MainGameColonist>();
            foreach (var c in Roster)
            {
                if (c.Fatigue < MainGameData.FatigueRestThreshold) continue;
                if (c.State != ColonistState.Idle && c.State != ColonistState.Operating
                    && c.State != ColonistState.Researching)
                    continue;
                tiredOut.Add(c);
            }
            if (tiredOut.Count > 0)
            {
                tiredOut.Sort((a, b) => a.Fatigue != b.Fatigue ? b.Fatigue.CompareTo(a.Fatigue) : a.Id.CompareTo(b.Id));
                var resting = new List<MainGameColonist>();
                var exhausted = new List<MainGameColonist>();
                foreach (var c in tiredOut)
                {
                    if (freeBeds > 0 && c.TrySetState(ColonistState.Resting, Week))
                    {
                        c.RestWeeksLeft = CycleCount(1);
                        freeBeds--;
                        resting.Add(c);
                    }
                    else
                    {
                        exhausted.Add(c);
                    }
                }
                if (resting.Count > 0)
                    log.Add($"{NameList(resting)} {IsAre(resting)} resting for 7 days — worked too long.");
                if (exhausted.Count > 0)
                    log.Add($"{NameList(exhausted)} {IsAre(exhausted)} exhausted — no free bed to rest in.");
            }
        }

        /// <summary>
        /// Water, once per week, AFTER End Week ran the Atmosphere Processor. Sources in order: stock,
        /// Command Post reclaimer, recycled waste, then refined ice — only ice above one more week of
        /// processor ice, so the Atmosphere Processor never loses ice (or air) to drinking water.
        /// </summary>
        void SettleWater(List<string> log, int wasteProcessed)
        {
            IceToWaterLastWeek = 0;
            var wasThirsty = new HashSet<int>();
            foreach (var c in Roster)
            {
                if (c.Thirsty) wasThirsty.Add(c.Id);
                c.Thirsty = false;
            }

            int recycled = wasteProcessed / Math.Max(1, MainGameData.WastePerRecycledWater);
            int made = Slice("water:cp", MainGameData.CommandPostWaterPerWeek + RealisticPumpWaterPerWeek()) + recycled;
            int need = Slice("water:need", Roster.Count * MainGameData.WaterPerColonistPerWeek);
            int start = Water;
            Water += made;

            if (Water < need)
            {
                int spareIce = Math.Max(0, IceStock - IceReservedForProcessors());
                int perIce = Math.Max(1, MainGameData.WaterPerIce);
                int iceWanted = (need - Water + perIce - 1) / perIce;
                int ice = Math.Min(iceWanted, spareIce);
                if (ice > 0)
                {
                    IceStock -= ice;
                    IceToWaterLastWeek = ice;
                    Water += ice * perIce;
                    made += ice * perIce;
                    log.Add($"+{ice * perIce} water from {ice} leftover ice.");
                }
            }
            WaterMadeLastWeek = made;

            int drunk = Math.Min(need, Water);
            Water -= drunk;
            int shortUnits = need - drunk;
            if (shortUnits > 0)
            {
                // One unit is one colonist-week. The survey team carries theirs, last week's thirsty drink next.
                var order = new List<MainGameColonist>(Roster);
                order.Sort((a, b) =>
                {
                    bool aw = a.State == ColonistState.Surveying || a.State == ColonistState.SuitingUp;
                    bool bw = b.State == ColonistState.Surveying || b.State == ColonistState.SuitingUp;
                    if (aw != bw) return aw ? -1 : 1;
                    bool at = wasThirsty.Contains(a.Id), bt = wasThirsty.Contains(b.Id);
                    if (at != bt) return at ? -1 : 1;
                    return a.Id.CompareTo(b.Id);
                });
                int thirstyPeople = 0;
                for (int i = order.Count - shortUnits; i < order.Count; i++)
                {
                    if (i < 0) continue;
                    order[i].Thirsty = true;
                    order[i].PendingMorale -= Slice("thirst:" + order[i].Id, MainGameData.ThirstyMoraleLoss);
                    thirstyPeople++;
                }
                log.Add($"Water short — {thirstyPeople} colonist{(thirstyPeople == 1 ? "" : "s")} went thirsty. No spare ice after the Atmosphere Processor.");
                MainGameRadioChatter.OnLowWater(this);
            }
            else if (Water < start && Water < need && WaterLowAgainstStores())
            {
                // HGW-172: days of drinking water left, counting spare ice (2 water per ice) the crew can still melt.
                int perIceLeft = Math.Max(1, MainGameData.WaterPerIce);
                int drinkable = Water + Math.Max(0, IceStock - IceReservedForProcessors()) * perIceLeft;
                float weeklyNeed = Math.Max(1, Roster.Count * MainGameData.WaterPerColonistPerWeek);
                float weeks = drinkable / weeklyNeed;
                log.Add($"Water low — {Water} left, about {weeks * 7f:0.#} days.");
                MainGameRadioChatter.OnLowWater(this);
            }
        }

        /// <summary>
        /// HGW-172: the "Water low" line and its radio call only count when the tank plus the spare ice the crew can melt
        /// (above the Atmosphere Processor reserve) holds under 3 weeks of drinking water. A nearly empty tank with ice in
        /// stock is refilled at the next settle, so it is not short.
        /// </summary>
        bool WaterLowAgainstStores()
        {
            int perIce = Math.Max(1, MainGameData.WaterPerIce);
            int drinkable = Water + Math.Max(0, IceStock - IceReservedForProcessors()) * perIce;
            return drinkable < 3 * Roster.Count * MainGameData.WaterPerColonistPerWeek;
        }

        /// <summary>Ice kept back for next week's Atmosphere Processors (at least one processor's worth).</summary>
        int IceReservedForProcessors()
        {
            int processors = 0;
            foreach (var t in Board.Tiles)
                if (t.Building == MainGameBuildingId.Oxygen && !t.Broken) processors++;
            return Math.Max(1, processors) * MainGameData.Get(MainGameBuildingId.Oxygen).IceConsumedPerWeek;
        }

        // ── Early warnings: forecast the coming End Week so the player can act first ──

        /// <summary>One forecast warning. Higher severity re-shows the same warning within a week.</summary>
        public sealed class ColonyAlert
        {
            public string Key;
            public int Severity;
            public string Text;
        }

        readonly Dictionary<string, (int week, int severity)> alertsShown = new();
        int materialsWarnAffordable = -1;

        void ResetAlerts()
        {
            alertsShown.Clear();
            complaintsShown.Clear();
            restComplaintWeek = int.MinValue;
            materialsWarnAffordable = -1;
        }

        /// <summary>
        /// What will go wrong at the next End Week (or when the shuttle lands) unless the player acts.
        /// Pure read: nothing in the colony changes.
        /// </summary>
        public List<ColonyAlert> ForecastAlerts()
        {
            var list = new List<ColonyAlert>();
            int n = Roster.Count;
            if (n == 0 || ContractCancelled) return list;
            int days = (int)MainGameColonyTime.DaysPerWeek;

            // Food: landing crates + what the Greenhouses and the ship Hydroponics Rack will grow this week.
            int foodNeed = n * MainGameData.RationsPerColonistPerDay * days;
            int yield = ForecastFoodYield();
            int food = AvailableRations;
            if (food + yield < foodNeed)
            {
                int shortMeals = foodNeed - food - yield;
                Add(list, "food", 3, $"Food runs out within 7 days — {shortMeals} meal{(shortMeals == 1 ? "" : "s")} short. {Cap(FoodFix())}");
            }
            else if (foodNeed > yield)
            {
                float weeks = food / (float)(foodNeed - yield);
                if (weeks < 3f)
                    Add(list, "food", weeks < 2f ? 2 : 1, $"Rations run out in about {weeks * 7f:0.#} days — {FoodFix()}");
            }
            if (food + yield >= foodNeed && CountFinished(MainGameBuildingId.Greenhouse) > 0 && ForecastGreenhouseYield() == 0 && ColonistsWorking)
            {
                bool anyPowered = false;
                foreach (var gt in Board.Tiles)
                    if (gt.Building == MainGameBuildingId.Greenhouse && !gt.Broken && IsPowered(gt.Index)) { anyPowered = true; break; }
                if (anyPowered)
                    Add(list, "greenhouse", 1, "Solar Greenhouse will sit idle — no free colonist to staff it.");
            }

            // Water: tanks + Command Post + recycled waste, then only spare ice above the processor's.
            int waterNeed = n * MainGameData.WaterPerColonistPerWeek;
            int produced = n * MainGameData.WastePerColonistPerDay * days;
            int processed = Math.Min(WasteCapacityPerDay * days, WasteBacklog + produced);
            int waterMade = MainGameData.CommandPostWaterPerWeek + processed / Math.Max(1, MainGameData.WastePerRecycledWater);
            int keepIce = 2 * IceReservedForProcessors();
            int spareIce = Math.Max(0, IceStock - keepIce);
            int waterSupply = Water + waterMade + spareIce * MainGameData.WaterPerIce;
            string waterFix = processed < WasteBacklog + produced
                ? (CanSuggestBuilding(MainGameBuildingId.Habitat)
                    ? (CanSuggestBuilding(MainGameBuildingId.WasteRecycler)
                        ? "a Waste Recycler processes more waste into water."
                        : "Habitat Domes recycle more waste into water.")
                    : "keep an Ice Aquifer running so there is spare ice for water.")
                : $"ice above {keepIce} can be refined into water.";
            if (waterSupply < waterNeed)
            {
                int dry = waterNeed - waterSupply;
                Add(list, "water", 3, $"Water short within 7 days — {dry} colonist{(dry == 1 ? "" : "s")} will go thirsty. {Cap(waterFix)}");
            }
            else if (waterMade < waterNeed)
            {
                float weeks = (Water + spareIce * MainGameData.WaterPerIce) / (float)(waterNeed - waterMade);
                if (weeks < 3f)
                    Add(list, "water", weeks < 2f ? 2 : 1, $"Water runs low in about {weeks * 7f:0.#} days — {waterFix}");
            }

            // Rest: a day off for everyone not resting, sick, or away on the survey.
            int needers = 0;
            foreach (var c in Roster)
            {
                if (c.State == ColonistState.Resting || c.State == ColonistState.Sick
                    || c.State == ColonistState.Surveying || c.State == ColonistState.SuitingUp)
                    continue;
                needers++;
            }
            if (needers > CommonsDayOffSeats)
            {
                string restFix = RestFix();
                if (!string.IsNullOrEmpty(restFix))
                    Add(list, "rest", 1, restFix);
            }

            string engineers = EngineersMaterialsWarning();
            if (!string.IsNullOrEmpty(engineers))
            {
                int afford = AffordableNeededBuildingCount();
                int sev = afford <= 0 ? 3 : afford <= 1 ? 2 : 1;
                Add(list, "materials", sev, engineers);
            }

            // Waste: storage fills, then a second week over makes someone sick.
            int cap = WasteCapacityPerDay;
            int netPerDay = n * MainGameData.WastePerColonistPerDay - cap;
            if (netPerDay > 0)
            {
                int endOfWeek = WasteBacklog + netPerDay * days;
                if (endOfWeek > MainGameData.WasteStorage)
                {
                    if (wasteWeeksOver >= CycleCount(MainGameData.WasteSickWeeks) - CycleCount(1))
                        Add(list, "waste", 3, $"Waste stays over {MainGameData.WasteStorage} again over the next few days — someone will fall sick. {Cap(WasteFix())}");
                    else
                        Add(list, "waste", 2, $"Waste passes {MainGameData.WasteStorage} within 7 days — morale will fall. {Cap(WasteFix())}");
                }
                else if (WasteBacklog + netPerDay * days * 2 > MainGameData.WasteStorage)
                {
                    Add(list, "waste", 1, $"Waste reaches {MainGameData.WasteStorage} in about 14 days — {WasteFix()}");
                }
            }

            // The shuttle: 6 more mouths within 2 weeks.
            if (!ShuttleLanded && ShuttleLandWeek >= 0)
            {
                int w = ShuttleLandWeek - Week;
                if (w >= 1 && w <= 2)
                {
                    int n2 = n + MainGameData.MainGameShuttleSize;
                    var parts = new List<string>(3);
                    if (cap < n2 * MainGameData.WastePerColonistPerDay) parts.Add($"waste {cap}/{n2 * MainGameData.WastePerColonistPerDay} a day");
                    int waterGap = n2 * MainGameData.WaterPerColonistPerWeek - waterMade;
                    if (waterGap > 0 && Water + spareIce * MainGameData.WaterPerIce < waterGap * 3)
                        parts.Add($"water {MainGameColony.PerDay(waterMade)}/{MainGameColony.PerDay(n2 * MainGameData.WaterPerColonistPerWeek)} a day");
                    if (parts.Count > 0)
                        Add(list, "shuttle", w == 1 ? 2 : 1, $"Shuttle lands in {SpanText(HoursUntilWeekMark(ShuttleLandWeek))} with {MainGameData.MainGameShuttleSize} more — {string.Join(", ", parts)}.");
                }
            }

            // Pads with no crew, and who would be needed.
            if (ColonistsWorking)
            {
                foreach (var site in Board.Sites)
                {
                    if (SiteCrewAssigned(site)) continue;
                    string need = SiteWaitingFor(site.Tile);
                    string name = MainGameData.Get(site.Id).DisplayName;
                    Add(list, "crew:" + site.Tile, 1, string.IsNullOrEmpty(need)
                        ? $"{name} is waiting for a crew."
                        : $"{name} is waiting — needs {need}.");
                }
            }

            // People, by name: about to be too tired, unwilling, hungry, thirsty, or sick.
            var tired = new List<MainGameColonist>();
            var nearRefuse = new List<MainGameColonist>();
            var refusing = new List<MainGameColonist>();
            var hungry = new List<MainGameColonist>();
            var thirsty = new List<MainGameColonist>();
            var sick = new List<MainGameColonist>();
            int tiredLine = MainGameData.FatigueRestThreshold - MainGameData.WorkFatiguePerWeek;
            foreach (var c in Roster)
            {
                bool working = c.State == ColonistState.Building || c.State == ColonistState.Operating
                    || c.State == ColonistState.Researching || c.State == ColonistState.Surveying;
                if (working && c.Fatigue >= tiredLine && c.Fatigue < MainGameData.FatigueRestThreshold) tired.Add(c);
                if (c.State == ColonistState.Sick) sick.Add(c);
                if (c.Thirsty) thirsty.Add(c);
                else if (c.Hungry) hungry.Add(c);
                if (c.State == ColonistState.Sick || c.State == ColonistState.Resting) continue;
                if (c.Morale < MainGameData.WorkThreshold) refusing.Add(c);
                else if (c.Morale < MainGameData.WorkThreshold + 10) nearRefuse.Add(c);
            }
            if (refusing.Count > 0)
                Add(list, "refuse", Math.Min(3, 1 + refusing.Count / 4), $"{NameList(refusing)} refuse{(refusing.Count == 1 ? "s" : "")} new jobs — morale under {MainGameData.WorkThreshold}.");
            if (nearRefuse.Count > 0)
                Add(list, "morale", 1, $"{NameList(nearRefuse)} {IsAre(nearRefuse)} close to refusing work — morale near {MainGameData.WorkThreshold}.");
            if (tired.Count > 0)
                Add(list, "tired", Math.Min(3, tired.Count), $"{NameList(tired)} {IsAre(tired)} nearly worn out — {(tired.Count == 1 ? "rests" : "rest")} for 7 days soon.");
            if (thirsty.Count > 0)
                Add(list, "thirsty", Math.Min(3, 1 + thirsty.Count / 4), $"{NameList(thirsty)} {IsAre(thirsty)} thirsty — they won't volunteer.");
            if (hungry.Count > 0)
                Add(list, "hungry", Math.Min(3, 1 + hungry.Count / 4), $"{NameList(hungry)} {IsAre(hungry)} hungry — they won't volunteer. {HungerFix()}");
            if (sick.Count > 0)
                Add(list, "sick", 1, $"{NameList(sick)} {IsAre(sick)} sick — off all jobs while they recover.");

            AppendFabricationForecastAlerts(list);
            AppendQrfCivilForecastAlerts(list);
            list.Sort((a, b) => b.Severity.CompareTo(a.Severity));
            return list;
        }

        static void Add(List<ColonyAlert> list, string key, int severity, string text) =>
            list.Add(new ColonyAlert { Key = key, Severity = severity, Text = text });

        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        /// <summary>
        /// Warnings not shown yet this week (or worse than when shown), most severe first. Marks them shown.
        /// </summary>
        public List<string> TakeNewAlerts(int max)
        {
            var fresh = new List<string>();
            if (max <= 0) return fresh;
            if (AffordableNeededBuildingCount() > MainGameData.MaterialsWarnBuildingLimit)
                materialsWarnAffordable = -1;
            foreach (var a in ForecastAlerts())
            {
                if (a.Key == "materials")
                {
                    int afford = AffordableNeededBuildingCount();
                    if (materialsWarnAffordable >= 0 && afford >= materialsWarnAffordable)
                        continue;
                    materialsWarnAffordable = afford;
                }
                else if (alertsShown.TryGetValue(a.Key, out var seen) && seen.week == Week && a.Severity <= seen.severity)
                    continue;
                if (a.Key != "materials")
                    alertsShown[a.Key] = (Week, a.Severity);
                fresh.Add(a.Text);
                if (fresh.Count >= max) break;
            }
            return fresh;
        }

        /// <summary>End Week: the top new warnings go into the week log as "Heads up: …".</summary>
        void AppendHeadsUp(List<string> log)
        {
            foreach (string text in TakeNewAlerts(3))
                log.Add("Heads up: " + text);
        }

        public static int OutdoorFarmYieldForTrait(ColonistTrait trait, int skill, int tier = 0)
        {
            int s = Math.Clamp(skill, MainGameData.ColonistSkillRookie, MainGameData.ColonistSkillExpert);
            int grower = (MainGameData.OutdoorFarmRationsPerWeek + MainGameData.OutdoorFarmUpgradeMeals * Math.Max(0, tier)) * s / 2;
            if ((trait & ColonistTrait.Grower) != 0) return grower;
            return (grower + 1) / 2;
        }

        public static int OutdoorFarmYieldFor(MainGameColonist c, int tier = 0) =>
            c == null ? 0 : OutdoorFarmYieldForTrait(c.Traits, c.Skill, tier);

        public static int HydroponicsBuildingYieldForTrait(ColonistTrait trait, int skill, int tier = 0)
        {
            int s = Math.Clamp(skill, MainGameData.ColonistSkillRookie, MainGameData.ColonistSkillExpert);
            int grower = (MainGameData.HydroponicsRationsPerWeek + MainGameData.HydroponicsUpgradeMeals * Math.Max(0, tier)) * s / 2;
            if ((trait & ColonistTrait.Grower) != 0) return grower;
            return grower / 2;
        }

        public static int HydroponicsBuildingYieldFor(MainGameColonist c, int tier = 0) =>
            c == null ? 0 : HydroponicsBuildingYieldForTrait(c.Traits, c.Skill, tier);

        int ForecastOutdoorFarmYield()
        {
            if (!ColonistsWorking || !OutdoorFarmViable) return 0;
            bool growerFree = false, generalistFree = false, otherFree = false;
            foreach (var c in Roster)
            {
                if (!CanTakeNewJob(c)) continue;
                if (c.Has(ColonistTrait.Grower)) growerFree = true;
                else if (c.Has(ColonistTrait.Generalist)) generalistFree = true;
                else otherFree = true;
            }
            int yield = 0;
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.OutdoorFarm || t.Broken) continue;
                var op = FirstCrew(t.Index, ColonistState.Operating);
                int before = yield;
                if (op != null) yield += OutdoorFarmYieldFor(op, t.UpgradeTier);
                else if (growerFree) { yield += OutdoorFarmYieldForTrait(ColonistTrait.Grower, MainGameData.ColonistSkillTrained, t.UpgradeTier); growerFree = false; }
                else if (generalistFree) { yield += OutdoorFarmYieldForTrait(ColonistTrait.Generalist, MainGameData.ColonistSkillTrained, t.UpgradeTier); generalistFree = false; }
                else if (otherFree) { yield += OutdoorFarmYieldForTrait(ColonistTrait.Generalist, MainGameData.ColonistSkillTrained, t.UpgradeTier); otherFree = false; }
                yield = before + (int)System.Math.Floor((yield - before) * BypassOutputFactor(t) * EraOutputMultiplier(t));
            }
            return yield;
        }

        int ForecastGreenhouseYield(bool ignorePower = false)
        {
            if (!ColonistsWorking) return 0;
            bool growerFree = false, generalistFree = false, otherFree = false;
            foreach (var c in Roster)
            {
                if (!CanTakeNewJob(c)) continue;
                if (c.Has(ColonistTrait.Grower)) growerFree = true;
                else if (c.Has(ColonistTrait.Generalist)) generalistFree = true;
                else otherFree = true;
            }
            int yield = 0;
            foreach (var t in Board.Tiles)
            {
                if (t.Building != MainGameBuildingId.Greenhouse || t.Broken || (!ignorePower && !IsPowered(t.Index))) continue;
                var op = FirstCrew(t.Index, ColonistState.Operating);
                int before = yield;
                if (op != null) yield += GreenhouseYieldFor(op, t.UpgradeTier);
                else if (growerFree) { yield += GreenhouseYieldForTrait(ColonistTrait.Grower, MainGameData.ColonistSkillTrained, t.UpgradeTier); growerFree = false; }
                else if (generalistFree) { yield += GreenhouseYieldForTrait(ColonistTrait.Generalist, MainGameData.ColonistSkillTrained, t.UpgradeTier); generalistFree = false; }
                else if (otherFree) { yield += GreenhouseYieldForTrait(ColonistTrait.Generalist, MainGameData.ColonistSkillTrained, t.UpgradeTier); otherFree = false; }
                yield = before + (int)System.Math.Floor((yield - before) * BypassOutputFactor(t)); // jury-rigged greenhouse: half (forecast / remote camp food)
            }
            return yield;
        }

        /// <summary>
        /// Why hungry colonists still cannot volunteer, given the current greenhouse and ration state.
        /// </summary>
        string HungerFix()
        {
            int days = (int)MainGameColonyTime.DaysPerWeek;
            int need = Math.Max(1, Roster.Count * MainGameData.RationsPerColonistPerDay * days);
            int grown = ForecastFoodYield();
            int food = AvailableRations;
            int finished = CountFinished(MainGameBuildingId.Greenhouse);
            string hydro = HydroFoodFix();
            if (finished == 0 && !Unlocked.Contains(MainGameBuildingId.Greenhouse) && !string.IsNullOrEmpty(hydro))
                return Cap(hydro);
            if (finished > 0 && ColonistsWorking && grown == 0)
                return "The Solar Greenhouse needs a Grower or Generalist on shift.";
            if (food + grown >= need && finished > 0)
                return "Food from the Solar Greenhouse comes in a little every day once a Grower is on shift.";
            if (finished > 0)
                return $"The Solar Greenhouse grows {MainGameColony.PerDay(grown)} meals a day; the colony needs {MainGameColony.PerDay(need)}. Build another.";
            bool building = false;
            foreach (var s in Board.Sites)
                if (s.Id == MainGameBuildingId.Greenhouse) { building = true; break; }
            if (building)
                return "A Solar Greenhouse is still building — harvest comes when it finishes.";
            bool anyBrokenGreenhouse = false;
            foreach (var t in Board.Tiles)
                if (t.Building == MainGameBuildingId.Greenhouse && t.Broken) { anyBrokenGreenhouse = true; break; }
            if (anyBrokenGreenhouse)
                return "The Solar Greenhouse is damaged — approve repair so crops resume growing.";
            if (Unlocked.Contains(MainGameBuildingId.Greenhouse))
            {
                bool anyHungry = false;
                foreach (var c in Roster) if (c.Hungry) { anyHungry = true; break; }
                if (anyHungry || food < need)
                    return StarvingGreenhouseLine;
                return "Rations are stocked; build a Solar Greenhouse when ready to grow fresh food.";
            }
            return "The Solar Greenhouse card unlocks when the beds goal is done.";
        }

        public const string StarvingGreenhouseLine =
            "Crew is starving: play the Solar Greenhouse card (+10 meals a day). Racks alone can't feed the shuttle crew.";

        /// <summary>Food grown a week is below what the crew eats (or someone is hungry), the Greenhouse card is
        /// unlocked, and no Greenhouse is built or building. Drives the plain "play the Solar Greenhouse" hint.</summary>
        public bool NeedsGreenhouseForFood()
        {
            if (!Unlocked.Contains(MainGameBuildingId.Greenhouse)) return false;
            foreach (var t in Board.Tiles)
                if (t.Building == MainGameBuildingId.Greenhouse || t.Building == MainGameBuildingId.OutdoorFarm || t.Building == MainGameBuildingId.Hydroponics)
                    return false;
            foreach (var s in Board.Sites)
                if (s.Id == MainGameBuildingId.Greenhouse || s.Id == MainGameBuildingId.OutdoorFarm || s.Id == MainGameBuildingId.Hydroponics)
                    return false;
            int need = Math.Max(1, Roster.Count * MainGameData.RationsPerColonistPerDay * (int)MainGameColonyTime.DaysPerWeek);
            bool hungry = false;
            foreach (var c in Roster) if (c.Hungry) { hungry = true; break; }
            // HGW-364: Don't claim the crew is starving when nobody is hungry and plenty of rations are stocked.
            if (!hungry && AvailableRations >= need) return false;
            return hungry || ForecastFoodYield() < need;
        }

        string FoodFix()
        {
            string hydro = HydroFoodFix();
            if (!string.IsNullOrEmpty(hydro) && CountFinished(MainGameBuildingId.Greenhouse) == 0
                && !Unlocked.Contains(MainGameBuildingId.Greenhouse))
                return hydro;
            int finished = CountFinished(MainGameBuildingId.Greenhouse);
            bool building = false;
            foreach (var s in Board.Sites)
                if (s.Id == MainGameBuildingId.Greenhouse) { building = true; break; }
            if (finished > 0 && ColonistsWorking && ForecastGreenhouseYield() == 0)
                return "the Solar Greenhouse needs a Grower or Generalist on shift.";
            if (building)
                return "a Solar Greenhouse is still building.";
            if (!string.IsNullOrEmpty(hydro) && ForecastFoodYield() < Roster.Count * MainGameData.RationsPerColonistPerDay * (int)MainGameColonyTime.DaysPerWeek)
                return hydro;
            if (Unlocked.Contains(MainGameBuildingId.Greenhouse))
                return finished > 0 ? "build another Solar Greenhouse." : "build a Solar Greenhouse.";
            return "the Solar Greenhouse card unlocks when the beds goal is done.";
        }

        string RestFix()
        {
            // An Urban Green Commons that is already built or building is not the fix (it may just be unpowered),
            // so don't ask the player to build one they already have.
            if (CountFinished(MainGameBuildingId.Commons) > 0) return "";
            foreach (var s in Board.Sites)
                if (s.Id == MainGameBuildingId.Commons) return "";
            return CanSuggestBuilding(MainGameBuildingId.Commons)
                ? "A Commons would make our days off count."
                : "";
        }

        int restComplaintWeek = int.MinValue;

        bool CanActOnCommons()
        {
            if (ContractCancelled || DustStormActive) return false;
            if (GetStock(MainGameResourceId.Minerals) < PlacementCost(MainGameBuildingId.Commons)) return false;
            return SpareKwAfterBuilds() >= LoadKwFor(MainGameBuildingId.Commons);
        }

        bool CanSuggestBuilding(MainGameBuildingId id)
        {
            if (Unlocked.Contains(id)) return true;
            if (CountFinished(id) > 0) return true;
            foreach (var s in Board.Sites)
                if (s.Id == id) return true;
            return false;
        }

        bool CanFitMoreCrewQuarters()
        {
            for (int q = 0; q < CrewQuartersCount; q++)
                if (CrewQuartersStateOf(q) == MainGameHydroRackState.ReadyToFit)
                    return true;
            return false;
        }

        string BedFix()
        {
            var hab = MainGameData.Get(MainGameBuildingId.Habitat);
            int extra = MainGameData.CrewQuartersBunksPerBay;
            if (CrewQuartersJobActive)
                return "Crew Quarters are still being fitted (click the Starship to go inside).";
            // HGW-407 pass 5: a dome that is coming or waiting for power is the answer, not another dome.
            if (CountSitesOf(MainGameBuildingId.Habitat) > 0)
                return $"The Habitat Dome is being built (+{hab.Beds} beds).";
            string dark = DarkDomeLine();
            if (dark.Length > 0) return dark;
            bool quarters = CanFitMoreCrewQuarters();
            bool habitat = CanSuggestBuilding(MainGameBuildingId.Habitat);
            if (quarters && habitat)
                return CountFinished(MainGameBuildingId.Habitat) > 0
                    ? $"Click the Starship to go inside and fit Crew Quarters (+{extra} bunks), or build another Modular Habitat Dome (+{hab.Beds} beds)."
                    : $"Click the Starship to go inside and fit Crew Quarters (+{extra} bunks), or build a Modular Habitat Dome (+{hab.Beds} beds).";
            if (quarters)
                return $"Click the Starship to go inside and fit Crew Quarters (+{extra} bunks).";
            if (habitat)
                return CountFinished(MainGameBuildingId.Habitat) > 0
                    ? $"Build another Modular Habitat Dome (+{hab.Beds} beds)."
                    : $"Build a Modular Habitat Dome (+{hab.Beds} beds).";
            return "The ship's bunks are in use. Habitat Domes unlock after the Deep-Core Mining Laser.";
        }

        string WasteFix()
        {
            // PK item 67: point to the dedicated Waste Recycler first.
            // HGW-407: a finished recycler that is processing is never "under construction" and is not suggested again as new.
            if (WasteRecyclerActiveCount > 0)
                return CountStanding(MainGameBuildingId.WasteRecycler) > 1
                    ? $"let the Waste Recyclers keep running (+{MainGameData.WasteRecyclerPerDay} a day each)."
                    : $"keep the Waste Recycler running, or build another Waste Recycler (+{MainGameData.WasteRecyclerPerDay} a day).";
            if (WasteRecyclerOfflineCount > 0 && WasteRecyclerSitesCount == 0)
                return CableWorkPendingFor(MainGameBuildingId.WasteRecycler)
                    ? $"the cord crew is cabling the Waste Recycler (+{MainGameData.WasteRecyclerPerDay} a day)."
                    : $"Connect Power to the Waste Recycler (+{MainGameData.WasteRecyclerPerDay} a day), or build another Waste Recycler.";
            if (WasteRecyclerSitesCount > 0)
                return $"the Waste Recycler is being built (+{MainGameData.WasteRecyclerPerDay} a day once it is finished and powered).";
            if (CanSuggestBuilding(MainGameBuildingId.WasteRecycler))
                return $"build a Waste Recycler (+{MainGameData.WasteRecyclerPerDay} a day)"
                    + (CanSuggestBuilding(MainGameBuildingId.Habitat) ? $", or Habitat Domes (+{MainGameData.HabitatWastePerDay} a day each)." : ".");
            return CanSuggestBuilding(MainGameBuildingId.Habitat)
                ? $"build Habitat Domes (+{MainGameData.HabitatWastePerDay} a day each)."
                : "the Command Post handles waste until Habitat Domes unlock after the Deep-Core Mining Laser.";
        }

        // ── HUD readout ──────────────────────────────────────────────────────────

        /// <summary>Two short lines for the top of the stats panel: needs and who is doing what.</summary>
        public void AppendNeedsSummary(StringBuilder sb)
        {
            int days = (int)MainGameColonyTime.DaysPerWeek;
            int weekNeed = Math.Max(1, Roster.Count * MainGameData.RationsPerColonistPerDay * days);
            float weeks = AvailableRations / (float)weekNeed;
            // Brian t121u: meters read in days (weekly use / 7).
            sb.Append("NEEDS · Food ").Append(AvailableRations).Append(" (").Append((weeks * days).ToString("0")).Append(" days)")
                .Append(" · Water ").Append(Water).Append(" (")
                .Append((Water / (float)Math.Max(1, Roster.Count * MainGameData.WaterPerColonistPerWeek) * days).ToString("0"))
                .Append(" days)")
                .Append(" · Rest ").Append(Roster.Count).Append('/').Append(Roster.Count)
                .Append(" · Waste ").Append(WasteBacklog).Append('/').Append(MainGameData.WasteStorage)
                .Append(" (handles ").Append(WasteCapacityPerDay).Append('/').Append(Roster.Count * MainGameData.WastePerColonistPerDay).Append(" a day)") // PK item 67
                .AppendLine();

            sb.Append("CREW · ").Append(CountState(ColonistState.Idle)).Append(" idle");
            AppendCount(sb, CountState(ColonistState.Building), "building");
            AppendCount(sb, CountState(ColonistState.Operating), "on shift");
            AppendCount(sb, CountState(ColonistState.SuitingUp) + CountState(ColonistState.Surveying), "survey");
            AppendCount(sb, CountState(ColonistState.Researching), "research");
            AppendCount(sb, CountState(ColonistState.Resting), "resting");
            AppendCount(sb, CountState(ColonistState.Sick), "sick");
            sb.AppendLine();
        }

        /// <summary>Top of the stats panel: needs, crew, and the two most urgent warnings (read only).</summary>
        void AppendColonyAtAGlance(StringBuilder sb)
        {
            if (Roster.Count == 0) return;
            AppendNeedsSummary(sb);
            AppendRegolithSummary(sb);
            AppendCo2Summary(sb);
            AppendTechSummary(sb);
            var alerts = ForecastAlerts();
            for (int i = 0; i < alerts.Count && i < 2; i++)
                sb.Append("! ").AppendLine(alerts[i].Text);
            sb.AppendLine();
        }

        /// <summary>
        /// Item 57: plain-words activity for the colonist hover tooltip ("Surveying", "Repairing Windmill",
        /// "Laying power cable", "Unloading cargo pod", "Operating Oxygen Generator", "Sick — Quarantined (3 days left)"...).
        /// </summary>
        public string ColonistActivityText(MainGameColonist c)
        {
            if (c == null) return "";
            switch (c.State)
            {
                case ColonistState.Building:
                {
                    if (IsHydroRackBuilder(c))
                        return HydroJobActive
                            ? $"Fitting Hydroponics Rack {HydroJobRack() + 1}"
                            : $"Fitting {QuartersName(CrewQuartersJob())}";
                    if (IsCableCrew(c)) return "Laying power cable to the " + CableJobTargetName();
                    string repair = RepairJobLabel(c.JobTile);
                    if (repair != null) return repair;
                    string site = null;
                    foreach (var st in Board.Sites)
                        if (st.Tile == c.JobTile) { site = MainGameData.Get(st.Id).DisplayName; break; }
                    if (site == null && c.JobTile >= 0 && c.JobTile < Board.Tiles.Count
                        && Board.Tiles[c.JobTile].Building != MainGameBuildingId.None)
                        site = MainGameData.Get(Board.Tiles[c.JobTile].Building).DisplayName;
                    return "Building " + (site ?? "a pad");
                }
                case ColonistState.Operating:
                {
                    var tile = c.JobTile >= 0 && c.JobTile < Board.Tiles.Count ? Board.Tiles[c.JobTile] : null;
                    return "Operating " + (tile != null ? MainGameData.Get(tile.Building).DisplayName : "a building");
                }
                case ColonistState.Surveying: return "Surveying";
                case ColonistState.Deployed: return "Deployed";
                case ColonistState.QrfStandby: return "QRF standby";
                case ColonistState.SuitingUp: return "Suiting up for the survey";
                case ColonistState.Researching: return "Researching";
                case ColonistState.Resting: return "Resting";
                case ColonistState.Sick:
                {
                    int days = CycleDays(Math.Max(0, c.SickWeeksLeft));
                    return days > 0
                        ? $"Sick — Quarantined ({days} {(days == 1 ? "day" : "days")} left)"
                        : "Sick — Quarantined";
                }
                default:
                    if (IsPodCrew(c))
                    {
                        TryGetPodCrewLeg(c.Id, out _, out bool salvage);
                        return salvage ? "Salvaging cargo pod" : "Unloading cargo pod";
                    }
                    return "Idle";
            }
        }

        // ── Map dots (MainGameColonistDots reads these; no Unity calls here) ─────

        /// <summary>
        /// Tile a colonist's map dot belongs on: the build pad or building they run, the Survey Team's
        /// current trail tile, a bed when resting, else their home (a finished Habitat Domes, or the
        /// Command Post if none are finished). Idle, suiting up, and research use home; sick go to the Starship (item 59).
        /// </summary>
        public int ColonistDotTile(MainGameColonist c, int homeTile, int restTile, int surveyTile)
        {
            if (c == null) return homeTile;
            int home = DotHomeTile(c);
            switch (c.State)
            {
                case ColonistState.Building:
                case ColonistState.Operating:
                    return c.JobTile >= 0 ? c.JobTile : home;
                case ColonistState.Surveying:
                    return surveyTile >= 0 ? surveyTile : home;
                case ColonistState.Resting:
                    return restTile >= 0 ? restTile : home;
                case ColonistState.Idle:
                    // PK item 49: cargo pod haulers work out of the Starship's door.
                    return IsPodCrew(c) ? HomeTileIndex() : home;
                case ColonistState.Sick:
                    // Item 59: sick crew quarantine in the Starship Rest & Med Bay, not in a shared Habitat Dome.
                    return HomeTileIndex();
                default:
                    return home;
            }
        }

        /// <summary>The Command Post tile (fallback home when no Habitat Domes are finished).</summary>
        public int DotHomeTile() => HomeTileIndex();

        /// <summary>
        /// Home tile for a colonist's map dot: a finished Habitat Domes if any exist (spread across
        /// all finished habitats by round-robin, stable per colonist id, each dome has 10 beds),
        /// else the Command Post.
        /// </summary>
        public int DotHomeTile(MainGameColonist c)
        {
            int camp = HomeTileIndex();
            if (c == null) return camp;
            int habitats = 0;
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                var t = Board.Tiles[i];
                if (t.Building == MainGameBuildingId.Habitat && !t.Broken) habitats++;
            }
            if (habitats == 0) return camp;
            int pick = c.Id % habitats;
            int n = 0;
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                var t = Board.Tiles[i];
                if (t.Building != MainGameBuildingId.Habitat || t.Broken) continue;
                if (n == pick) return i;
                n++;
            }
            return camp;
        }

        /// <summary>First finished Habitat Domes (beds) for resting colonists, or -1 (they rest at the Command Post).</summary>
        public int DotRestTile()
        {
            for (int i = 0; i < Board.Tiles.Count; i++)
            {
                var t = Board.Tiles[i];
                if (t.Building == MainGameBuildingId.Habitat && !t.Broken) return i;
            }
            return -1;
        }

        /// <summary>Item 27: outdoor plants whose operator works in a suit. Greenhouse and Science Lab are pressurized, indoor work.</summary>
        public static bool IsOutdoorOperatorBuilding(MainGameBuildingId id) =>
            id == MainGameBuildingId.Oxygen
            || id == MainGameBuildingId.RegolithProcessor
            || id == MainGameBuildingId.Co2Collector
            || id == MainGameBuildingId.SabatierPlant;

        /// <summary>
        /// Item 27: is this colonist's dot outdoors (EVA) right now? True for a build or repair pad, the Survey
        /// Team (suiting up and on the trail), and operating an outdoor plant. Ship-interior fits (Hydroponics
        /// Rack / Crew Quarters on the Command Post tile) stay inside the hull. Everything else (idle, resting,
        /// sick, researching, a greenhouse or lab shift) is inside a pressurized building, so the dot is hidden.
        /// </summary>
        public bool DotIsOutdoors(MainGameColonist c)
        {
            if (c == null) return false;
            switch (c.State)
            {
                case ColonistState.Building:
                    // PK item 35: ship-interior builds have no walk and are not EVA pad work.
                    return !IsHydroRackBuilder(c);
                case ColonistState.Surveying:
                case ColonistState.SuitingUp:
                    return true;
                case ColonistState.Operating:
                    return c.JobTile >= 0 && c.JobTile < Board.Tiles.Count
                        && IsOutdoorOperatorBuilding(Board.At(c.JobTile).Building);
                case ColonistState.Idle:
                    return IsPodCrew(c); // PK item 49: unloading the cargo pod is EVA work
                default:
                    return false;
            }
        }

        /// <summary>
        /// PK "Idle crew go aboard" (Brian t284u). Visual rule, derived from state and the clock so it needs no save
        /// field: a colonist with no job (Idle) is aboard the Starship, and crew that work outdoors (a build pad or an
        /// outdoor plant) walk back aboard when they are off shift (break, evening, night). Aboard = drawn inside the
        /// Command Post (hidden); the colonist still counts in every colony total. A new job flips this and they walk out.
        /// The Survey Team keeps its own on-foot timeline.
        /// </summary>
        public bool DotGoesAboard(MainGameColonist c, bool offDuty)
        {
            if (c == null) return false;
            if (c.State == ColonistState.Idle) return !IsPodCrew(c); // PK item 49: pod haulers are outside
            if (c.State == ColonistState.Surveying || c.State == ColonistState.SuitingUp) return false;
            return offDuty && DotIsOutdoors(c);
        }

        /// <summary>Who is on which job, grouped (one short line per job).</summary>
        void AppendJobs(StringBuilder sb)
        {
            var order = new List<string>();
            var groups = new Dictionary<string, List<string>>();
            foreach (var c in Roster)
            {
                string label;
                switch (c.State)
                {
                    case ColonistState.Building:
                    {
                        if (IsHydroRackBuilder(c))
                        {
                            label = HydroJobActive
                                ? $"Fitting Hydroponics Rack {HydroJobRack() + 1} (inside)"
                                : $"Fitting {QuartersName(CrewQuartersJob())} (inside)";
                            break;
                        }
                        string site = "a pad";
                        foreach (var s in Board.Sites)
                            if (s.Tile == c.JobTile) { site = MainGameData.Get(s.Id).DisplayName; break; }
                        label = IsCableCrew(c) ? "Laying cable to the " + CableJobTargetName() : (RepairJobLabel(c.JobTile) ?? "Building " + site);
                        break;
                    }
                    case ColonistState.Operating:
                    {
                        var tile = c.JobTile >= 0 && c.JobTile < Board.Tiles.Count ? Board.Tiles[c.JobTile] : null;
                        label = "On shift · " + (tile != null ? MainGameData.Get(tile.Building).DisplayName : "a building");
                        break;
                    }
                    case ColonistState.Researching: label = "Research"; break;
                    case ColonistState.SuitingUp:
                    case ColonistState.Surveying: label = "Survey Team"; break;
                    case ColonistState.Resting: label = "Resting"; break;
                    case ColonistState.Sick: label = "Sick"; break;
                    default: label = IsPodCrew(c) ? "Unloading the cargo pod (EVA)" : "Idle"; break;
                }
                if (!groups.TryGetValue(label, out var names))
                {
                    names = new List<string>();
                    groups[label] = names;
                    order.Add(label);
                }
                names.Add(c.FirstName);
            }
            order.Sort((a, b) => (a == "Idle" ? 1 : 0).CompareTo(b == "Idle" ? 1 : 0));
            sb.AppendLine("JOBS");
            foreach (var label in order)
                sb.Append(label).Append(": ").AppendLine(string.Join(", ", groups[label]));
        }

        void AppendNeedsAndRoster(StringBuilder sb)
        {
            var team = SurveyTeam();
            if (team.Count > 0)
                sb.Append("Survey Team: ").Append(NameList(team)).AppendLine();

            int shown = 0, more = 0;
            var care = new StringBuilder();
            foreach (var c in Roster)
            {
                string why = c.State == ColonistState.Sick ? "sick"
                    : c.Thirsty ? "thirsty"
                    : c.Hungry ? "hungry"
                    : c.Fatigue >= MainGameData.FatigueRestThreshold && c.State != ColonistState.Resting ? "exhausted"
                    : c.MissedRest ? "no day off"
                    : null;
                if (why == null) continue;
                if (shown >= 4) { more++; continue; }
                if (shown > 0) care.Append(", ");
                care.Append(c.FirstName).Append(" (").Append(why).Append(')');
                shown++;
            }
            if (shown > 0)
            {
                sb.Append("Needs care: ").Append(care);
                if (more > 0) sb.Append(" +").Append(more);
                sb.AppendLine();
            }
        }

        static void AppendCount(StringBuilder sb, int n, string label)
        {
            if (n <= 0) return;
            sb.Append(" · ").Append(n).Append(' ').Append(label);
        }

        // ── Colonist complaints (food, beds, rest) ───────────────────────────────

        /// <summary>A named colonist speaking up about something the colony is about to run out of.</summary>
        public sealed class ColonistComplaint
        {
            public string Key;
            /// <summary>1 = running low soon, 2 = out / short now.</summary>
            public int Level;
            public string Speaker;
            public string Role;
            public string Text;
            public string Line => $"{Speaker} ({Role}): \"{Text}\"";
        }

        readonly Dictionary<string, (int level, int week)> complaintsShown = new();

        /// <summary>
        /// What the crew would complain about right now, with real numbers. Pure read.
        /// Food: runs out within 3 weeks (level 1) or this week (level 2).
        /// Beds: the shuttle lands within 3 weeks with more people than beds (level 1),
        /// or people are already without a bed (level 2). Rest: fewer rest seats than people.
        /// </summary>
        public List<ColonistComplaint> ForecastComplaints()
        {
            var list = new List<ColonistComplaint>();
            int n = Roster.Count;
            if (n == 0 || ContractCancelled) return list;
            int days = (int)MainGameColonyTime.DaysPerWeek;

            int foodNeed = n * MainGameData.RationsPerColonistPerDay * days;
            int yield = ForecastFoodYield();
            int food = AvailableRations;
            string grownPhrase = yield > 0 ? $", we grow {yield}" : "";
            if (food + yield < foodNeed)
            {
                int shortMeals = foodNeed - food - yield;
                string grown = yield > 0 ? $" and we grow {yield}" : "";
                string text = food <= 0
                    ? $"We're out of food. We eat {MainGameColony.PerDay(foodNeed)} meals a day{grownPhrase} and we're {shortMeals} short. {Cap(FoodFix())}"
                    : $"Food runs out within 7 days. We have {food} rations{grown}, we eat {MainGameColony.PerDay(foodNeed)} a day, so we're {shortMeals} meals short. {Cap(FoodFix())}";
                list.Add(MakeComplaint("food", 2, FoodSpeaker(), text));
            }
            else if (foodNeed > yield)
            {
                float weeks = food / (float)(foodNeed - yield);
                if (weeks <= 3f)
                    list.Add(MakeComplaint("food", 1, FoodSpeaker(),
                        $"We've got about {weeks * 7f:0.#} days of food left ({food} rations, we eat {MainGameColony.PerDay(foodNeed)} a day{(yield > 0 ? $", we grow {MainGameColony.PerDay(yield)}" : "")}). {Cap(FoodFix())}"));
            }

            int beds = TotalBeds();
            string bedFix = BedFix();
            if (ShuttleLanded && beds < n)
            {
                int without = n - beds;
                list.Add(MakeComplaint("beds", 2, BedSpeaker(),
                    MainGameStep <= 3 && beds < MainGameData.BedsGoal
                        ? $"{without} of us have no bed. There are {beds} beds for {n} people (need {MainGameData.BedsGoal} beds for the colony target). {bedFix}"
                        : $"{without} of us have no bed. There are {beds} beds for {n} people. {bedFix}"));
            }
            else if (!ShuttleLanded && ShuttleLandWeek >= 0)
            {
                int w = ShuttleLandWeek - Week;
                int targetBeds = Math.Max(n + MainGameData.MainGameShuttleSize, MainGameData.BedsGoal);
                if (w >= 0 && w <= 3 && beds < targetBeds)
                {
                    string when = $"in {SpanText(HoursUntilWeekMark(ShuttleLandWeek))}";
                    list.Add(MakeComplaint("beds", 1, BedSpeaker(),
                        $"The shuttle lands {when} with {MainGameData.MainGameShuttleSize} more people — we need {targetBeds} beds ready (only {beds} now). {bedFix}"));
                }
            }

            int needers = 0;
            foreach (var c in Roster)
            {
                if (c.State == ColonistState.Resting || c.State == ColonistState.Sick
                    || c.State == ColonistState.Surveying || c.State == ColonistState.SuitingUp)
                    continue;
                needers++;
            }
            if (needers > CommonsDayOffSeats)
            {
                string restFix = RestFix();
                // HGW-407 pass 3: only complain about a Commons when the player can build and power one now.
                if (!string.IsNullOrEmpty(restFix) && CanActOnCommons())
                    list.Add(MakeComplaint("rest", 1, BedSpeaker(), restFix));
            }

            var overtime = OvertimeComplaint();
            if (overtime != null) list.Add(overtime);
            AddHazardComplaints(list);

            list.Sort((a, b) => b.Level.CompareTo(a.Level));
            return list;
        }

        /// <summary>
        /// Overtime (Brian t611u). There is no overtime rule of its own: working colonists gain
        /// fatigue each week and rest a week at <see cref="MainGameData.FatigueRestThreshold"/> when a bed
        /// or lander bunk is free; builders finish the build first. "Overtime" here means:
        /// level 2, someone is past the rest line and still on the job (no free bed, or a build to finish);
        /// level 1, a shift worker (Atmosphere Processor, Greenhouse, research) reaches the rest line after
        /// one more week and no free colonist with the right trait could take the shift over.
        /// The most tired worker speaks and names the job, the numbers, and who the rotation is missing.
        /// Pure read; changes no fatigue, rest, or job rules.
        /// </summary>
        ColonistComplaint OvertimeComplaint()
        {
            int limit = MainGameData.FatigueRestThreshold;
            int nextWeekLine = limit - MainGameData.WorkFatiguePerWeek;
            int beds = TotalBeds() + MainGameData.CommandPostRestBunks;
            int resting = CountState(ColonistState.Resting);
            bool bedFree = beds - resting > 0;
            var over = new List<MainGameColonist>();
            var soon = new List<MainGameColonist>();
            foreach (var c in Roster)
            {
                if (c.State == ColonistState.Surveying || c.State == ColonistState.SuitingUp) continue; // away
                if (c.State != ColonistState.Operating && c.State != ColonistState.Researching
                    && c.State != ColonistState.Building)
                    continue;
                // Past the line with a bed free: they rest at End Week, so only the shift cover matters.
                bool pastLine = c.Fatigue >= limit && (c.State == ColonistState.Building || !bedFree);
                if (pastLine) over.Add(c);
                else if (c.Fatigue >= nextWeekLine && c.State != ColonistState.Building
                         && FindShiftRelief(c) == null)
                    soon.Add(c);
            }
            var group = over.Count > 0 ? over : soon;
            if (group.Count == 0) return null;
            group.Sort((a, b) => a.Fatigue != b.Fatigue ? b.Fatigue.CompareTo(a.Fatigue) : a.Id.CompareTo(b.Id));
            var who = group[0];
            string job = JobPhrase(who);
            string need = ShiftTraitName(who);
            string others = "";
            if (group.Count > 1)
            {
                var rest = group.GetRange(1, group.Count - 1);
                others = over.Count > 0
                    ? $" {NameList(rest)} {IsAre(rest)} past it too."
                    : $" {NameList(rest)} {IsAre(rest)} close too.";
            }

            if (over.Count > 0)
            {
                if (who.State == ColonistState.Building)
                    return MakeComplaint("overtime", 2, who,
                        $"I'm working overtime {job}: fatigue {who.Fatigue}, we rest at {limit}, but the build has to finish first.{others} Give the next build to someone fresher so I can take a day off.");
                var relief = FindShiftRelief(who);
                string dome = BedFix().TrimEnd('.');
                string fix = relief != null
                    ? $"Free up a bed ({dome}) so {relief.FirstName} can take my shift."
                    : $"We need a free bed ({dome}) and another {need} for {ShiftNoun(who)}.";
                return MakeComplaint("overtime", 2, who,
                    $"I'm working overtime {job}: fatigue {who.Fatigue}, we rest at {limit}, but there's nowhere to rest: {resting} of us fill all {beds} beds and bunks.{others} {fix}");
            }

            return MakeComplaint("overtime", 1, who,
                $"Soon I'll be into overtime {job} (fatigue {who.Fatigue}, we rest at {limit}), and there's no free {need} to take over my shift.{others} Keep another {need} free for the rotation.");
        }

        // ── Shift skill and automatic rotation (Brian t612u / t614u) ─────────────

        public static string SkillTitle(int skill)
        {
            if (skill >= MainGameData.ColonistSkillExpert) return "Expert";
            if (skill >= MainGameData.ColonistSkillVeteran) return "Veteran";
            if (skill <= MainGameData.ColonistSkillRookie) return "Rookie";
            return "Trained";
        }

        static int ClampedSkill(MainGameColonist c) =>
            c == null ? MainGameData.ColonistSkillTrained
                : Math.Clamp(c.Skill, MainGameData.ColonistSkillRookie, MainGameData.ColonistSkillExpert);

        /// <summary>
        /// Greenhouse meals a week. A Trained Grower still grows 70 (unchanged) at tier 0.
        /// Yield is (base + 20 per building tier) × skill / 2, then half if a Generalist is covering.
        /// At tier 0: Rookie Grower 35, Trained 70, Veteran 105, Expert 140;
        /// Generalist cover 17, 35, 52, 70.
        /// </summary>
        public static int GreenhouseYieldFor(MainGameColonist op) =>
            GreenhouseYieldFor(op, 0);

        public static int GreenhouseYieldFor(MainGameColonist op, int upgradeTier) =>
            op == null ? 0 : GreenhouseYieldForTrait(op.Traits, ClampedSkill(op), upgradeTier);

        public static int GreenhouseYieldForTrait(ColonistTrait traits, int skill) =>
            GreenhouseYieldForTrait(traits, skill, 0);

        public static int GreenhouseYieldForTrait(ColonistTrait traits, int skill, int upgradeTier)
        {
            int s = Math.Clamp(skill, MainGameData.ColonistSkillRookie, MainGameData.ColonistSkillExpert);
            int tier = Math.Clamp(upgradeTier, 0, MainGameData.BuildingUpgradeTierCap);
            int grower = (MainGameData.GreenhouseRationsPerWeek + MainGameData.GreenhouseUpgradeMeals * tier) * s / 2;
            return (traits & ColonistTrait.Grower) != 0 ? grower : grower / 2;
        }

        /// <summary>Weekly work fatigue. Shifts (operating / research) scale with skill: Rookie 20, Trained 15, Veteran 10, Expert 5. Builds and surveys stay at 15.</summary>
        public static int ShiftFatigueFor(MainGameColonist c)
        {
            if (c == null) return MainGameData.WorkFatiguePerWeek;
            // Endurance (item 13): ±1 fatigue per point away from neutral 3 (TBD). Neutral colonists are unchanged.
            int endurance = (MainGameData.AttributeNeutral - ClampedAttribute(c.Endurance)) * MainGameData.EnduranceFatigueStep;
            if (c.State != ColonistState.Operating && c.State != ColonistState.Researching)
                return Math.Max(1, MainGameData.WorkFatiguePerWeek + endurance);
            return Math.Max(1, MainGameData.WorkFatiguePerWeek
                - (ClampedSkill(c) - MainGameData.ColonistSkillTrained) * MainGameData.SkillFatigueStep
                + endurance);
        }

        /// <summary>
        /// At End Week, after this week's harvest and before fatigue is added: a shift worker at
        /// fatigue 65 or more hands the post to the best free relief (highest skill, then lowest
        /// fatigue, specialist before Generalist). Builders mid-build and survey crews are left
        /// alone. No bed is required to hand off; the tired worker rests if they are past 80 and
        /// a bunk is free, otherwise they go idle.
        /// </summary>
        void RotateShifts(List<string> log)
        {
            LastRotationNote = "";
            var tired = new List<MainGameColonist>();
            foreach (var c in Roster)
            {
                if (c.State != ColonistState.Operating && c.State != ColonistState.Researching) continue;
                if (c.Fatigue >= MainGameData.RotationHandOffFatigue) tired.Add(c);
            }
            if (tired.Count == 0) return;
            tired.Sort((a, b) => a.Fatigue != b.Fatigue ? b.Fatigue.CompareTo(a.Fatigue) : a.Id.CompareTo(b.Id));

            int freeBeds = TotalBeds() + MainGameData.CommandPostRestBunks - CountState(ColonistState.Resting);
            var taken = new List<MainGameColonist>();
            foreach (var who in tired)
            {
                var relief = FindShiftRelief(who, taken);
                if (relief == null) continue;
                var state = who.State;
                int tile = who.JobTile;
                taken.Add(relief);
                if (who.Fatigue >= MainGameData.FatigueRestThreshold && freeBeds > 0
                    && who.TrySetState(ColonistState.Resting, Week))
                {
                    who.RestWeeksLeft = CycleCount(1);
                    freeBeds--;
                }
                else
                    who.TrySetState(ColonistState.Idle, Week);
                relief.TrySetState(state, Week, tile);
                string line = RotationNote(who, relief);
                LastRotationNote = string.IsNullOrEmpty(LastRotationNote) ? line : LastRotationNote + " " + line;
                log?.Add(line);
            }
        }

        string RotationNote(MainGameColonist from, MainGameColonist to)
        {
            string job = ShiftNoun(from).Replace("my shift", "the shift");
            // ShiftNoun uses the worker's current state; the tired one is already idle, so pass the relief once they are on the job.
            if (to.State == ColonistState.Researching) job = "research";
            else if (to.State == ColonistState.Operating && to.JobTile >= 0 && to.JobTile < Board.Tiles.Count)
                job = $"the {MainGameData.Get(Board.At(to.JobTile).Building).DisplayName} shift";
            bool greenhouse = to.State == ColonistState.Operating && to.JobTile >= 0 && to.JobTile < Board.Tiles.Count
                && Board.At(to.JobTile).Building == MainGameBuildingId.Greenhouse;
            string role = greenhouse && !to.Has(ColonistTrait.Grower) ? "Generalist" : RoleName(to.Traits);
            string who = $"{to.FirstName} ({SkillTitle(ClampedSkill(to))} {role}, skill {ClampedSkill(to)})";
            string tired = $"{from.FirstName} (fatigue {from.Fatigue})";
            string result;
            if (to.State == ColonistState.Operating && to.JobTile >= 0 && to.JobTile < Board.Tiles.Count
                && Board.At(to.JobTile).Building == MainGameBuildingId.Greenhouse)
            {
                int y = GreenhouseYieldFor(to);
                bool cover = !to.Has(ColonistTrait.Grower);
                result = cover
                    ? $"Yield is {MainGameColony.PerDay(y)} meals a day — a Generalist covers at half a Grower's output."
                    : $"Yield is {MainGameColony.PerDay(y)} meals a day.";
            }
            else
            {
                int fat = ShiftFatigueFor(to);
                result = fat < MainGameData.WorkFatiguePerWeek
                    ? $"They tire more slowly ({MainGameColony.PerDay(fat)} fatigue a day)."
                    : fat > MainGameData.WorkFatiguePerWeek
                        ? $"They tire faster ({MainGameColony.PerDay(fat)} fatigue a day)."
                        : $"They tire at the usual rate ({MainGameColony.PerDay(fat)} fatigue a day).";
            }
            return $"{who} took over {job} from {tired}. {result}";
        }

        /// <summary>Best idle, willing, fresh relief for this shift, or null.</summary>
        MainGameColonist FindShiftRelief(MainGameColonist worker) => FindShiftRelief(worker, null);

        MainGameColonist FindShiftRelief(MainGameColonist worker, List<MainGameColonist> exclude)
        {
            ColonistTrait slot = ShiftTrait(worker);
            if (slot == ColonistTrait.None) return null;
            var primary = PrimaryTrait(slot);
            int holdEngineers = 0;
            if (primary != ColonistTrait.Engineer)
                holdEngineers = UnstaffedOperatorPosts(MainGameBuildingId.Oxygen);
            MainGameColonist best = null;
            foreach (var c in Roster)
            {
                if (c == worker || !CanTakeNewJob(c) || (c.Traits & slot) == 0) continue;
                if (c.Hungry || c.Thirsty) continue;
                if (c.Fatigue >= MainGameData.RotationReliefMaxFatigue) continue;
                if (exclude != null && exclude.Contains(c)) continue;
                if (holdEngineers > 0 && c.Has(ColonistTrait.Engineer))
                {
                    int freeEng = 0;
                    foreach (var o in Roster)
                    {
                        if (o == worker || o == c) continue;
                        if (!CanTakeNewJob(o) || !o.Has(ColonistTrait.Engineer) || o.Hungry || o.Thirsty) continue;
                        if (o.Fatigue >= MainGameData.RotationReliefMaxFatigue) continue;
                        if (exclude != null && exclude.Contains(o)) continue;
                        freeEng++;
                    }
                    if (freeEng < holdEngineers) continue;
                }
                if (best == null || BetterRelief(c, best, primary)) best = c;
            }
            return best;
        }

        static bool BetterRelief(MainGameColonist a, MainGameColonist b, ColonistTrait primary)
        {
            int as_ = ClampedSkill(a), bs = ClampedSkill(b);
            if (as_ != bs) return as_ > bs;
            bool ap = a.Has(primary), bp = b.Has(primary);
            if (ap != bp) return ap;
            if (a.Fatigue != b.Fatigue) return a.Fatigue < b.Fatigue;
            return a.Id < b.Id;
        }

        // ── Request crew (Brian t612u) ───────────────────────────────────────────

        static readonly ColonistTrait[] RequestableTraits =
        {
            ColonistTrait.Builder, ColonistTrait.Engineer, ColonistTrait.Surveyor,
            ColonistTrait.Scientist, ColonistTrait.Grower, ColonistTrait.Hauler, ColonistTrait.Generalist
        };

        static readonly (string name, ColonistTrait traits)[] ExtraCrewNames =
        {
            ("Rosa Lind", ColonistTrait.Engineer),
            ("Camille Dubois", ColonistTrait.Grower),
            ("Hector Alvarez", ColonistTrait.Builder),
            ("Mei Chen", ColonistTrait.Scientist),
            ("Samir Khan", ColonistTrait.Surveyor),
            ("Grace Okonkwo", ColonistTrait.Hauler),
            ("Nils Bergman", ColonistTrait.Generalist),
            ("Amara Diallo", ColonistTrait.Engineer),
            ("Pietro Rossi", ColonistTrait.Grower),
            ("Asha Mensah", ColonistTrait.Builder),
            ("Lars Holm", ColonistTrait.Scientist),
            ("Yuki Iwasaki", ColonistTrait.Surveyor),
            ("Nora Feldman", ColonistTrait.Hauler),
            ("Omar Farouk", ColonistTrait.Generalist),
        };

        public bool CrewRequestPending => crewRequestArriveWeek >= 0;
        public ColonistTrait CrewRequestTrait => crewRequestTrait;
        public string CrewRequestName => crewRequestName;
        public int ExtraCrewTotal => extraCrewTotal;
        /// <summary>The week mark the requested crew lands at (for real-time text).</summary>
        public int CrewRequestArriveWeekMark => crewRequestArriveWeek;
        public int CrewRequestWeeksLeft =>
            !CrewRequestPending ? 0 : Math.Max(0, crewRequestArriveWeek - Week);

        public int ExtraCrewOf(ColonistTrait trait) =>
            extraCrewByType.TryGetValue(trait, out int n) ? n : 0;

        void ClearCrewRequest()
        {
            crewRequestTrait = ColonistTrait.None;
            crewRequestArriveWeek = -1;
            crewRequestName = "";
            extraCrewTotal = 0;
            extraCrewByType.Clear();
        }

        void ArriveRequestedCrew(List<string> log)
        {
            if (!CrewRequestPending || Week + 1 < crewRequestArriveWeek) return;
            string name = UniqueCrewName(crewRequestName);
            var who = new MainGameColonist
            {
                Id = Roster.Count,
                Name = name,
                Traits = crewRequestTrait,
                Morale = Satisfaction,
                IdleSinceWeek = Week,
                Skill = MainGameData.ColonistSkillVeteran
            };
            RollAttributes(who);
            Roster.Add(who);
            extraCrewTotal++;
            extraCrewByType.TryGetValue(crewRequestTrait, out int n);
            extraCrewByType[crewRequestTrait] = n + 1;
            string line = $"{who.Name} ({SkillTitle(who.Skill)} {RoleName(who.Traits)}) landed and is ready for the rotation.";
            LastCrewRequestNote = line;
            log?.Add(line);
            crewRequestTrait = ColonistTrait.None;
            crewRequestArriveWeek = -1;
            crewRequestName = "";
        }

        /// <summary>
        /// Pay for a colonist of this type to arrive in two weeks. Cost is
        /// <see cref="MainGameData.CrewRequestMaterialsCost"/> (starting value, adjustable).
        /// Unlocks after the shuttle lands. Needs a free bed and three weeks of food.
        /// </summary>
        public bool TryRequestCrew(ColonistTrait trait, out string message)
        {
            message = CrewRequestRefusal(trait);
            if (!string.IsNullOrEmpty(message))
            {
                LastCrewRequestNote = message;
                return false;
            }
            string name = NextCrewName(trait);
            if (!TrySpendStock(MainGameResourceId.Minerals, MainGameData.CrewRequestMaterialsCost))
            {
                message = $"Need {MainGameData.CrewRequestMaterialsCost} materials (have {GetStock(MainGameResourceId.Minerals)}).";
                LastCrewRequestNote = message;
                return false;
            }
            crewRequestTrait = trait;
            crewRequestName = name;
            crewRequestArriveWeek = Week + MainGameData.CrewRequestArrivalWeeks;
            int beds = TotalBeds();
            int after = Roster.Count + 1;
            message = $"A new {SkillTitle(MainGameData.ColonistSkillVeteran)} {RoleName(trait)}, {name}, lands in about {WeeksAsDays(MainGameData.CrewRequestArrivalWeeks)}. Beds {after}/{beds} after.";
            LastCrewRequestNote = message;
            return true;
        }

        bool RosterHasTrait(ColonistTrait trait)
        {
            foreach (var c in Roster)
                if (c.Has(trait)) return true;
            return false;
        }

        public string CrewRequestRefusal(ColonistTrait trait)
        {
            if ((int)trait == 0 || Array.IndexOf(RequestableTraits, trait) < 0)
                return "Pick a colonist type to request.";
            if (!ShuttleLanded)
                return "Unlocks after the shuttle lands.";
            if (CrewRequestPending)
            {
                int w = CrewRequestWeeksLeft;
                string when = $"in about {SpanText(HoursUntilWeekMark(crewRequestArriveWeek))}";
                return $"{crewRequestName} ({RoleName(crewRequestTrait)}) is already on the way, landing {when}.";
            }
            if (extraCrewTotal >= CrewRequestCap)
                return $"The crew is at the cap ({CrewRequestCap} extra colonists).";
            int haveType = ExtraCrewOf(trait);
            if (haveType >= MainGameData.CrewRequestMaxPerType)
                return $"You already have {haveType} extra {RoleName(trait)}s (max {MainGameData.CrewRequestMaxPerType}).";
            int beds = TotalBeds();
            int needBeds = Roster.Count + 1;
            if (beds < needBeds)
                return $"Not enough beds — {beds} beds for {needBeds} people. {BedFix()}";
            int days = (int)MainGameColonyTime.DaysPerWeek;
            int foodNeed = needBeds * MainGameData.RationsPerColonistPerDay * days;
            int yield = ForecastFoodYield();
            int food = AvailableRations;
            if (foodNeed > yield)
            {
                bool needsFirstGrower = trait == ColonistTrait.Grower && !RosterHasTrait(ColonistTrait.Grower);
                float minWeeks = needsFirstGrower ? 1f : 3f;
                float weeks = food / (float)(foodNeed - yield);
                if (food + yield < foodNeed || weeks < minWeeks)
                {
                    int greenhouses = CountFinished(MainGameBuildingId.Greenhouse);
                    bool greenhouseQueued = false;
                    foreach (var site in Board.Sites)
                        if (site.Id == MainGameBuildingId.Greenhouse) { greenhouseQueued = true; break; }
                    string greenhouseHint = greenhouses > 0 || greenhouseQueued
                        ? "Build another Solar Greenhouse first."
                        : "Build a Solar Greenhouse first.";
                    string buildHint = ActiveCampIndex != 0 && !AnyHydroRackComplete
                        ? "Build a Hydroponics Rack (right-click Command Center) or Solar Greenhouse first."
                        : greenhouseHint;
                    if (ActiveCampIndex != 0 && !AnyHydroRackComplete && (greenhouses > 0 || greenhouseQueued))
                        buildHint = "Build a Hydroponics Rack (right-click Command Center) or another Solar Greenhouse first.";
                    return $"Food would last only {(food + yield < foodNeed ? 0 : weeks * 7f):0.#} days with one more person ({food} rations, the colony would eat {MainGameColony.PerDay(foodNeed)} a day). {buildHint}";
                }
            }
            int have = GetStock(MainGameResourceId.Minerals);
            if (have < MainGameData.CrewRequestMaterialsCost)
                return $"Need {MainGameData.CrewRequestMaterialsCost} materials (have {have}).";
            return "";
        }

        string NextCrewName(ColonistTrait trait)
        {
            foreach (var (name, t) in ExtraCrewNames)
            {
                if (t != trait) continue;
                if (!RosterHasName(name) && crewRequestName != name) return name;
            }
            foreach (var (name, _) in ExtraCrewNames)
                if (!RosterHasName(name) && crewRequestName != name) return name;
            return RoleName(trait) + " " + (Roster.Count + 1);
        }

        string UniqueCrewName(string wanted)
        {
            if (!RosterHasName(wanted)) return wanted;
            for (int n = 2; n < 20; n++)
            {
                string alt = wanted + " " + n;
                if (!RosterHasName(alt)) return alt;
            }
            return wanted;
        }

        bool RosterHasName(string name)
        {
            foreach (var c in Roster)
                if (c.Name == name) return true;
            return false;
        }


        ColonistTrait ShiftTrait(MainGameColonist worker)
        {
            if (worker.State == ColonistState.Researching) return ColonistTrait.Scientist;
            if (IsHydroRackOperator(worker)) return ColonistTrait.Grower | ColonistTrait.Generalist;
            if (worker.State == ColonistState.Operating && worker.JobTile >= 0 && worker.JobTile < Board.Tiles.Count)
                return OperatorFor(Board.At(worker.JobTile).Building);
            return ColonistTrait.None;
        }

        string ShiftTraitName(MainGameColonist worker)
        {
            var t = ShiftTrait(worker);
            if (t == (ColonistTrait.Grower | ColonistTrait.Generalist)) return "Grower or Generalist";
            if (t == RegolithOperator) return "Hauler or Generalist";
            if (t == Co2Operator) return "Engineer or Generalist";
            return t == ColonistTrait.None ? "worker" : t.ToString();
        }

        string ShiftNoun(MainGameColonist worker)
        {
            if (worker.State == ColonistState.Researching) return "research";
            if (IsHydroRackOperator(worker)) return "the Hydroponics Rack shift";
            if (worker.State == ColonistState.Operating && worker.JobTile >= 0 && worker.JobTile < Board.Tiles.Count)
                return $"the {MainGameData.Get(Board.At(worker.JobTile).Building).DisplayName} shift";
            return "my shift";
        }

        string JobPhrase(MainGameColonist worker)
        {
            switch (worker.State)
            {
                case ColonistState.Researching:
                case ColonistState.Operating:
                    return "on " + ShiftNoun(worker);
                case ColonistState.Building:
                    if (IsCableCrew(worker)) return "laying cable";
                    foreach (var site in Board.Sites)
                        if (site.Tile == worker.JobTile)
                            return $"building the {MainGameData.Get(site.Id).DisplayName}";
                    if (RepairOnTile(worker.JobTile))
                        return $"repairing the {MainGameData.Get(Board.Tiles[worker.JobTile].Building).DisplayName}";
                    return "on the build";
            }
            return "on the job";
        }

        /// <summary>
        /// Complaints to show now: new, changed, or worse than last time. Each condition speaks at most
        /// once per week unless it gets worse, and forgets itself once solved so it can speak again later.
        /// </summary>
        public List<ColonistComplaint> TakeNewComplaints()
        {
            var fresh = new List<ColonistComplaint>();
            var now = ForecastComplaints();
            var live = new HashSet<string>();
            foreach (var c in now) live.Add(c.Key);
            var solved = new List<string>();
            foreach (var key in complaintsShown.Keys)
                if (!live.Contains(key)) solved.Add(key);
            foreach (var key in solved) complaintsShown.Remove(key);

            foreach (var c in now)
            {
                if (complaintsShown.TryGetValue(c.Key, out var seen))
                {
                    if (c.Level == seen.level) continue;
                    if (c.Level < seen.level && seen.week == Week) continue;
                }
                if (c.Key == "rest")
                {
                    // The day-off count flickers as crew rest; don't repeat this complaint every week.
                    if (restComplaintWeek != int.MinValue && Week - restComplaintWeek < 8 && Week >= restComplaintWeek) continue;
                    restComplaintWeek = Week;
                }
                complaintsShown[c.Key] = (c.Level, Week);
                // The plain corner alert would say the same thing; the colonist already did.
                alertsShown[c.Key] = (Week, 3);
                fresh.Add(c);
            }
            return fresh;
        }

        /// <summary>True while this complaint's condition is still unsolved.</summary>
        public bool ComplaintStillActive(string key)
        {
            foreach (var c in ForecastComplaints())
                if (c.Key == key) return true;
            return false;
        }

        ColonistComplaint MakeComplaint(string key, int level, MainGameColonist who, string text) => new ColonistComplaint
        {
            Key = key,
            Level = level,
            Speaker = who != null && !string.IsNullOrEmpty(who.Name) ? who.Name : "Crew",
            Role = who != null ? RoleName(who.Traits) : "Colonist",
            Text = text
        };

        static string RoleName(ColonistTrait traits)
        {
            foreach (ColonistTrait t in new[] { ColonistTrait.Grower, ColonistTrait.Engineer, ColonistTrait.Builder,
                         ColonistTrait.Scientist, ColonistTrait.Surveyor, ColonistTrait.Hauler, ColonistTrait.Generalist })
                if ((traits & t) != 0) return t.ToString();
            return "Colonist";
        }

        MainGameColonist FoodSpeaker()
        {
            foreach (var c in Roster) if (c.Hungry && c.State != ColonistState.Surveying) return c;
            foreach (var c in Roster) if (c.Has(ColonistTrait.Grower) && c.State != ColonistState.Surveying) return c;
            return PickSpeaker(0);
        }

        MainGameColonist BedSpeaker()
        {
            foreach (var c in Roster) if (c.MissedRest && c.State != ColonistState.Surveying) return c;
            return PickSpeaker(3);
        }

        MainGameColonist PickSpeaker(int salt)
        {
            if (Roster.Count == 0) return null;
            int start = Math.Abs(Week + salt) % Roster.Count;
            for (int i = 0; i < Roster.Count; i++)
            {
                var c = Roster[(start + i) % Roster.Count];
                if (c.State != ColonistState.Surveying && c.State != ColonistState.SuitingUp) return c;
            }
            return Roster[start];
        }

        // ── Tests / probes ───────────────────────────────────────────────────────

        public void DebugSetRoster(IEnumerable<(string name, ColonistTrait traits)> people)
        {
            Roster.Clear();
            surveyReserved = false;
            ReservedRations = 0;
            siteWaitReason.Clear();
            if (people == null) return;
            foreach (var (name, traits) in people)
            {
                Roster.Add(new MainGameColonist
                {
                    Id = Roster.Count,
                    Name = name,
                    Traits = traits,
                    Morale = Satisfaction,
                    IdleSinceWeek = Week
                });
            }
        }

        public void DebugSetRations(int rations)
        {
            Rations = Math.Max(0, rations);
            ReservedRations = Math.Min(ReservedRations, Rations);
        }

        public void DebugSetWasteBacklog(int backlog) => WasteBacklog = Math.Max(0, backlog);

        public void DebugSetWater(int water) => Water = Math.Max(0, water);

        public void DebugScheduleShuttle(int landWeek) => ShuttleLandWeek = landWeek;
    }
}
