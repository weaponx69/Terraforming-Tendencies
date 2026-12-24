using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Population growth and crew generations (PK item 18 gaps pass, Brian t682u). Settlers land on colony ships at
    /// transfer windows; children are born across the 12-year skips; people age and retire, and the next generation
    /// takes over their work (the approved <see cref="MainGameColony.NextGenerationOf"/> hand-off). Numbers are TBD.
    /// </summary>
    public static class MainGamePopulationData
    {
        /// <summary>A colony ship every this many shifts (a compressed Earth–Mars transfer window, about 26 months).</summary>
        public const int ShipEveryShifts = 6;
        public const int ShipSettlers = 3;
        /// <summary>Children raised during a 12-year skip, as a share of the camp's crew.</summary>
        public const float BirthShare = 0.15f;
        /// <summary>At most this many children come of age per 12-year skip (a small colony, not a boom).</summary>
        public const int BirthMaxPerSkip = 4;
        /// <summary>Settlers and births need this many shifts of food with them counted (same as Request crew).</summary>
        public const int FoodRunwayShifts = 3;
        public const int RetireAge = 65;
        public const int ComeOfAge = 18;

        public static readonly string[] FirstNames =
        {
            "Ines", "Tariq", "Mira", "Jalen", "Noor", "Elias", "Zara", "Kofi", "Lina", "Ravi", "Selma", "Tao", "Ada", "Imre",
            "Kaia", "Oren", "Freya", "Sami", "Wen", "Luca", "Amina", "Teo", "Hedda", "Arjun", "Nia", "Bram", "Esme", "Dario",
            "Yara", "Finn", "Rumi", "Isla", "Matteo", "Saskia", "Juno", "Kwame"
        };

        public static readonly string[] FamilyNames =
        {
            "Arden", "Castell", "Okoye", "Varga", "Lindgren", "Moreno", "Hale", "Nakamura", "Brandt", "Sorensen", "Achebe", "Quist"
        };

        /// <summary>Landing ages 24–42 by arrival order (no age was saved before the gaps pass).</summary>
        public static int DefaultAge(int id) => 24 + ((id * 7) % 19 + 19) % 19;
    }

    public sealed partial class MainGameColony
    {
        /// <summary>Colony week when the next colony ship lands (−1 before the terraform chapter).</summary>
        public int NextShipWeek { get; private set; } = -1;
        public int SettlersLanded { get; private set; }
        public int BornOnMars { get; private set; }
        public int Retirements { get; private set; }
        public string LastPopulationNote { get; private set; } = "";
        int nameCounter;

        /// <summary>Everyone on Mars: the camp in view plus every other camp's crew.</summary>
        public int PopulationTotal
        {
            get
            {
                int n = Roster.Count;
                foreach (var s in planetSectors)
                    if ((s.Founded || s.TravelShiftsLeft > 0) && s.Index != ActiveCampIndex) n += s.Crew.Count; // PK 26: crews on the way still count
                return n;
            }
        }

        public int FreeBeds => Math.Max(0, TotalBeds() - Roster.Count);

        void ResetPopulationForNewRun()
        {
            NextShipWeek = -1;
            SettlersLanded = 0;
            BornOnMars = 0;
            Retirements = 0;
            LastPopulationNote = "";
            nameCounter = 0;
        }

        void StartPopulationClock()
        {
            if (NextShipWeek < 0) NextShipWeek = Week + MainGamePopulationData.ShipEveryShifts;
        }

        /// <summary>True when the camp in view can feed <paramref name="people"/> for the food runway (Request crew rule).</summary>
        bool FoodRunwayFor(int people)
        {
            int need = people * MainGameData.RationsPerColonistPerDay * (int)MainGameColonyTime.DaysPerWeek;
            int yield = ForecastGreenhouseYield();
            if (need <= yield) return true;
            int food = AvailableRations;
            if (food + yield < need) return false;
            return food / (float)(need - yield) >= MainGamePopulationData.FoodRunwayShifts;
        }

        /// <summary>How many more people the camp in view has beds and food for (at most <paramref name="max"/>).</summary>
        public int RoomForNewcomers(int max)
        {
            int n = Math.Min(max, FreeBeds);
            while (n > 0 && !FoodRunwayFor(Roster.Count + n)) n--;
            return Math.Max(0, n);
        }

        /// <summary>
        /// The people the contract asks for now ([design decision], gaps pass): the target of the first population goal
        /// still ahead on the ladder, or <see cref="MainGameWorksData.WinPopulation"/> once those are done. Colony ships
        /// and births fill up to it, so the colony grows goal by goal instead of without limit.
        /// </summary>
        public int PopulationTarget
        {
            get
            {
                var goals = MainGameWorksData.Goals;
                for (int i = Math.Max(0, TerraformMilestone); i < goals.Length; i++)
                    if (goals[i].Meter == 'N') return (int)goals[i].Target;
                return MainGameWorksData.WinPopulation;
            }
        }

        public int ShiftsToNextShip => NextShipWeek < 0 ? -1 : Math.Max(0, NextShipWeek - Week);

        public string PopulationLine()
        {
            string ship = NextShipWeek < 0 ? "" : $" · next colony ship in {(ShiftsToNextShip) * 7} day{((ShiftsToNextShip) * 7 == 1 ? "" : "s")}";
            return $"People {PopulationTotal} of {PopulationTarget} wanted (here {Roster.Count}, beds {TotalBeds()}){ship}";
        }

        ColonistTrait NeededTrait(int k)
        {
            int need = (Roster.Count + 1) * MainGameData.RationsPerColonistPerDay * (int)MainGameColonyTime.DaysPerWeek;
            if (ForecastGreenhouseYield() < need && k == 0) return ColonistTrait.Grower;
            if (Board.Sites.Count > 0 && k <= 1) return ColonistTrait.Builder;
            ColonistTrait[] turn = { ColonistTrait.Engineer, ColonistTrait.Generalist, ColonistTrait.Hauler, ColonistTrait.Scientist, ColonistTrait.Grower, ColonistTrait.Builder };
            return turn[(SettlersLanded + BornOnMars + k) % turn.Length];
        }

        string NewName(string family)
        {
            var first = MainGamePopulationData.FirstNames;
            for (int tries = 0; tries < first.Length * 2; tries++)
            {
                string name = first[nameCounter++ % first.Length] + " " + family;
                if (!RosterHasName(name)) return name;
            }
            return first[nameCounter++ % first.Length] + " " + family + " " + (Roster.Count + 1);
        }

        int NextColonistId()
        {
            int id = 0;
            foreach (var c in Roster) id = Math.Max(id, c.Id + 1);
            foreach (var s in planetSectors) foreach (var cs in s.Crew) id = Math.Max(id, cs.id + 1);
            return id;
        }

        static string FamilyOf(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Arden";
            int sp = name.LastIndexOf(' ');
            string fam = sp >= 0 ? name.Substring(sp + 1) : name;
            // "Hana Kim 2" style duplicates: use the word before the number.
            if (fam.Length > 0 && char.IsDigit(fam[0]) && sp > 0)
            {
                int sp2 = name.LastIndexOf(' ', sp - 1);
                fam = name.Substring(sp2 + 1, sp - sp2 - 1);
            }
            return fam;
        }

        MainGameColonist AddNewcomer(ColonistTrait trait, int skill, int age, string family)
        {
            var c = new MainGameColonist
            {
                Id = NextColonistId(),
                Name = NewName(family),
                Traits = trait,
                Morale = Satisfaction,
                IdleSinceWeek = Week,
                Skill = skill,
                Age = age
            };
            RollAttributes(c);
            Roster.Add(c);
            return c;
        }

        /// <summary>Each shift of the terraform chapter: a colony ship lands at each transfer window.</summary>
        void TickPopulation(List<string> log, List<string> parts)
        {
            if (!TerraformChapterActive) return;
            if (NextShipWeek < 0) StartPopulationClock();
            if (Week < NextShipWeek) return;
            NextShipWeek = Week + MainGamePopulationData.ShipEveryShifts;
            int wanted = Math.Min(MainGamePopulationData.ShipSettlers, PopulationTarget - PopulationTotal);
            if (wanted <= 0)
            {
                LastPopulationNote = $"No settlers on this colony ship: the colony has the {PopulationTarget} people the contract asks for now. More come when the next population goal is on the list.";
                return;
            }
            int n = RoomForNewcomers(wanted);
            if (n <= 0)
            {
                LastPopulationNote = FreeBeds <= 0
                    ? "A colony ship came, but there are no free beds here, so its settlers stayed aboard. Build Habitat Domes."
                    : "A colony ship came, but food here would not last 21 days with more people, so its settlers stayed aboard. Build a Solar Greenhouse.";
                log?.Add(LastPopulationNote);
                parts.Add("colony ship turned away");
                return;
            }
            var names = new List<string>();
            var fams = MainGamePopulationData.FamilyNames;
            for (int k = 0; k < n; k++)
            {
                var c = AddNewcomer(NeededTrait(k), MainGameData.ColonistSkillTrained, 24 + (SettlersLanded * 5) % 13,
                    fams[(SettlersLanded + k) % fams.Length]);
                names.Add($"{c.Name} ({SkillTitle(c.Skill)} {RoleName(c.Traits)})");
                SettlersLanded++;
            }
            LastPopulationNote = $"A colony ship landed: {string.Join(", ", names)}. People {PopulationTotal}, beds here {Roster.Count}/{TotalBeds()}.";
            log?.Add(LastPopulationNote);
            parts.Add($"+{n} settler{(n == 1 ? "" : "s")}");
        }

        /// <summary>
        /// The 12-year skip for people: everyone ages 12 years; those past retirement hand over to the next generation
        /// (same type, taught skill, attributes halfway to the parent's); children raised in those years join as Rookies.
        /// Births stop short of the next population goal (section J: a skip never completes a goal).
        /// </summary>
        void SkipPopulation(List<string> bits)
        {
            var handed = new List<string>();
            foreach (var c in Roster) AgeAndMaybeHandOver(c, handed);
            foreach (var s in planetSectors)
            {
                if (!s.Founded || s.Index == ActiveCampIndex) continue;
                for (int i = 0; i < s.Crew.Count; i++)
                {
                    var cs = s.Crew[i];
                    var c = ColonistOf(cs, Week);
                    c.Age = cs.age > 0 ? cs.age : MainGamePopulationData.DefaultAge(cs.id);
                    if (!AgeAndMaybeHandOver(c, handed)) { cs.age = c.Age; continue; }
                    var save = SaveOf(c);
                    save.state = cs.state;
                    save.jobTile = cs.jobTile;
                    s.Crew[i] = save;
                }
            }
            if (handed.Count > 0)
                bits.Add(handed.Count <= 3 ? "a new generation: " + string.Join("; ", handed) : $"{handed.Count} retired and their children took over");

            int born = Roster.Count >= 6 ? Math.Clamp((int)(Roster.Count * MainGamePopulationData.BirthShare), 1, MainGamePopulationData.BirthMaxPerSkip) : 0;
            int popCap = (int)Math.Floor(SkipCap('N', PopulationTotal, PopulationTotal + born) + 0.0001f);
            born = Math.Min(born, Math.Max(0, popCap - PopulationTotal));
            born = Math.Min(born, Math.Max(0, PopulationTarget - PopulationTotal));
            born = Math.Min(born, RoomForNewcomers(born));
            if (born > 0)
            {
                for (int k = 0; k < born; k++)
                {
                    var parent = Roster[(BornOnMars * 5 + k * 3) % Roster.Count];
                    AddNewcomer(NeededTrait(k), MainGameData.ColonistSkillRookie, MainGamePopulationData.ComeOfAge, FamilyOf(parent.Name));
                    BornOnMars++;
                }
                bits.Add($"{born} born and raised on Mars joined the crew (people {PopulationTotal})");
            }
        }

        /// <summary>Adds 12 years. Past retirement the colonist's child takes the same job; returns true when that happened.</summary>
        bool AgeAndMaybeHandOver(MainGameColonist c, List<string> handed)
        {
            if (c.Age <= 0) c.Age = MainGamePopulationData.DefaultAge(c.Id);
            c.Age += MainGameWorksData.SkipYears;
            if (c.Age < MainGamePopulationData.RetireAge) return false;
            string parent = c.Name;
            var child = NextGenerationOf(c, c.Id, NewName(FamilyOf(c.Name)));
            c.Name = child.Name;
            c.Skill = child.Skill;
            c.Experience = 0;
            // Item 19: the child is a new person and starts with no personal Upgrade Points; the parent's unspent ones are not inherited.
            c.UpgradePoints = 0;
            foreach (var a in RolledAttributes) c.SetAttribute(a, child.GetAttribute(a));
            c.Age = 20 + (c.Id % 9);
            Retirements++;
            handed.Add($"{parent} retired; {c.Name} took over as {SkillTitle(c.Skill)} {RoleName(c.Traits)}");
            return true;
        }

        internal void CapturePopulation(MainGameColonySnapshot snap)
        {
            snap.populationSaved = true;
            snap.nextShipWeek = NextShipWeek;
            snap.settlersLanded = SettlersLanded;
            snap.bornOnMars = BornOnMars;
            snap.retirements = Retirements;
            snap.nameCounter = nameCounter;
            snap.lastPopulationNote = LastPopulationNote ?? "";
            snap.ledgerRunId = LedgerRunId ?? "";
            snap.ledgerCrewCapBonus = LedgerCrewCapBonus;
            snap.ledgerCrewCapBonus = LedgerCrewCapBonus;
        }

        internal void RestorePopulation(MainGameColonySnapshot snap)
        {
            NextShipWeek = snap.populationSaved ? snap.nextShipWeek : -1;
            SettlersLanded = snap.settlersLanded;
            BornOnMars = snap.bornOnMars;
            Retirements = snap.retirements;
            nameCounter = snap.nameCounter;
            LastPopulationNote = snap.lastPopulationNote ?? "";
            if (!string.IsNullOrEmpty(snap.ledgerRunId)) LedgerRunId = snap.ledgerRunId;
            LedgerCrewCapBonus = snap.ledgerCrewCapBonus;
            LedgerCrewCapBonus = snap.ledgerCrewCapBonus;
            if (TerraformChapterActive && NextShipWeek < 0) StartPopulationClock();
        }

        /// <summary>Tests: add Trained settlers at the camp in view, ignoring beds and food.</summary>
        public void DebugAddSettlers(int n)
        {
            var fams = MainGamePopulationData.FamilyNames;
            for (int k = 0; k < n; k++)
            {
                AddNewcomer(ColonistTrait.Generalist, MainGameData.ColonistSkillTrained, 30, fams[(SettlersLanded + k) % fams.Length]);
                SettlersLanded++;
            }
        }

        /// <summary>Tests: put the next colony ship this many shifts out.</summary>
        public void DebugScheduleColonyShip(int shiftsFromNow) => NextShipWeek = Week + Math.Max(0, shiftsFromNow);
    }
}
