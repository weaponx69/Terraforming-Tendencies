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
        /// <summary>Legacy weekly alias (kept for EditMode tests only; runtime uses realistic Earth–Mars synodic transfer windows).</summary>
        public const int ShipEveryShifts = 6;
        /// <summary>Realistic Earth–Mars Hohmann transfer window: ~26 months (2.14 years).</summary>
        public const float ShipIntervalYears = 2.14f;
        public const float ShipIntervalDays = ShipIntervalYears * 365f;
        public const int ShipSettlers = 3;
        /// <summary>Realistic annual rate of Mars-born children coming of age (as a share of crew per year).</summary>
        public const float BirthRatePerYear = 0.015f;
        /// <summary>Legacy 12-year birth share constant (kept for compatibility).</summary>
        public const float BirthShare = 0.15f;
        /// <summary>Maximum Mars-born youth joining per decade of simulation.</summary>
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
        /// <summary>Legacy week mark for EditMode tests; runtime uses continuous <see cref="NextShipDays"/>.</summary>
        public int NextShipWeek { get; private set; } = -1;
        /// <summary>Continuous days remaining until the next Earth–Mars synodic colony ship (−1 before terraform chapter).</summary>
        public float NextShipDays { get; private set; } = -1f;
        float ageYearsAccum;
        float birthAccum;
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
            NextShipDays = -1f;
            ageYearsAccum = 0f;
            birthAccum = 0f;
            SettlersLanded = 0;
            BornOnMars = 0;
            Retirements = 0;
            LastPopulationNote = "";
            nameCounter = 0;
        }

        void StartPopulationClock()
        {
            if (NextShipWeek < 0) NextShipWeek = Week + MainGamePopulationData.ShipEveryShifts;
            if (NextShipDays < 0f) NextShipDays = MainGamePopulationData.ShipIntervalDays;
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

        /// <summary>How many more people the camp in view has beds, food, power, and waste headroom for (at most <paramref name="max"/>).</summary>
        public int RoomForNewcomers(int max)
        {
            int n = Math.Min(max, FreeBeds);
            // Calm Age I scaling (HGW-413): do not grow crew faster than power or waste headroom.
            if (CurrentEra == MarsEra.FrontierLanding && n > 0)
            {
                var psum = GetPowerSummary();
                if ((psum != null && (psum.ColonyShortKw > 0 || psum.SplitGridShortKw > 0)) || ShipBatteryDrawKw() > 0)
                    return 0;
                int wasteCap = WasteCapacityPerDay;
                while (n > 0 && (Roster.Count + n) * MainGameData.WastePerColonistPerDay > wasteCap) n--;
            }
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
            EnsurePlanetaryPopulationFloor();
            string ship = "";
            if (NextShipDays >= 0f)
                ship = $" · next colony ship in {MainGameWorksData.FormatYears(NextShipDays / MainGameWorksData.DaysPerYear)}";
            else if (NextShipWeek >= 0)
                ship = $" · next colony ship in {(ShiftsToNextShip) * 7} day{((ShiftsToNextShip) * 7 == 1 ? "" : "s")}";
            return $"Mars Pop {MainGameEraData.FormatPopulation(PlanetaryPopulation)} (Gen {CurrentGeneration}) · Crew {PopulationTotal}/{PopulationTarget} (here {Roster.Count}, beds {TotalBeds()}){ship}";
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

        MainGameColonist AddNewcomer(ColonistTrait trait, int skill, int age, string family, int generation = 1, bool bornOnMars = false)
        {
            var c = new MainGameColonist
            {
                Id = NextColonistId(),
                Name = NewName(family),
                Traits = trait,
                Morale = Satisfaction,
                IdleSinceWeek = Week,
                Skill = skill,
                Age = age,
                AgeYears = age,
                Generation = Math.Max(1, generation),
                BornOnMars = bornOnMars
            };
            RollAttributes(c);
            Roster.Add(c);
            return c;
        }

        /// <summary>Continuous real-time colony ship check (no 7-day week chunking).</summary>
        void TickPopulationContinuous(float dtDays, List<string> log, List<string> parts)
        {
            if (!TerraformChapterActive || dtDays <= 0f) return;
            if (NextShipDays < 0f) StartPopulationClock();
            NextShipDays -= dtDays;
            while (NextShipDays <= 0f)
            {
                NextShipDays += MainGamePopulationData.ShipIntervalDays;
                LandColonyShip(log, parts);
            }
        }

        /// <summary>Legacy shift-based wrapper for EditMode tests.</summary>
        void TickPopulation(List<string> log, List<string> parts)
        {
            if (!TerraformChapterActive) return;
            if (NextShipWeek < 0) StartPopulationClock();
            if (Week < NextShipWeek) return;
            NextShipWeek = Week + MainGamePopulationData.ShipEveryShifts;
            LandColonyShip(log, parts);
        }

        void LandColonyShip(List<string> log, List<string> parts)
        {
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
                    ? (CountFinished(MainGameBuildingId.Habitat) > 0
                        ? "A colony ship came, but there are no free beds here, so its settlers stayed aboard. Build another Habitat Dome."
                        : "A colony ship came, but there are no free beds here, so its settlers stayed aboard. Build Habitat Domes.")
                    : (CountFinished(MainGameBuildingId.Greenhouse) > 0
                        ? "A colony ship came, but food here would not last 21 days with more people, so its settlers stayed aboard. Build another Solar Greenhouse."
                        : "A colony ship came, but food here would not last 21 days with more people, so its settlers stayed aboard. Build a Solar Greenhouse.");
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

        /// <summary>Legacy 12-year skip wrapper; delegates to continuous <see cref="AdvancePopulationYears"/>.</summary>
        void SkipPopulation(List<string> bits) => AdvancePopulationYears(MainGameWorksData.SkipYears, bits, null);

        /// <summary>
        /// Advances population continuously over <paramref name="years"/>: colonists age, retirees hand over to the next
        /// generation, Mars-born youth come of age proportionally to elapsed years, and Earth–Mars synodic colony ships land.
        /// </summary>
        void AdvancePopulationYears(float years, List<string> bits, List<string> log)
        {
            if (years <= 0f) return;
            ageYearsAccum += years;
            int wholeYears = (int)Math.Floor(ageYearsAccum + 1e-5f);
            if (wholeYears > 0)
            {
                ageYearsAccum -= wholeYears;
                var handed = new List<string>();
                foreach (var c in Roster) AgeAndMaybeHandOver(c, wholeYears, handed);
                foreach (var s in planetSectors)
                {
                    if (!s.Founded || s.Index == ActiveCampIndex) continue;
                    for (int i = 0; i < s.Crew.Count; i++)
                    {
                        var cs = s.Crew[i];
                        var c = ColonistOf(cs, Week);
                        c.Age = cs.age > 0 ? cs.age : MainGamePopulationData.DefaultAge(cs.id);
                        if (!AgeAndMaybeHandOver(c, wholeYears, handed)) { cs.age = c.Age; continue; }
                        var save = SaveOf(c);
                        save.state = cs.state;
                        save.jobTile = cs.jobTile;
                        s.Crew[i] = save;
                    }
                }
                if (handed.Count > 0)
                    bits?.Add(handed.Count <= 3 ? "a new generation: " + string.Join("; ", handed) : $"{handed.Count} retired and their children took over");
            }

            // Synodic colony ships arrive every ~2.14 years during multi-year simulation.
            var shipParts = new List<string>();
            TickPopulationContinuous(years * MainGameWorksData.DaysPerYear, log, shipParts);
            foreach (var sp in shipParts)
                if (sp.StartsWith("+", StringComparison.Ordinal)) bits?.Add(sp + " on colony ship");

            // Mars-born children come of age continuously with elapsed years.
            if (Roster.Count >= 6)
            {
                birthAccum += Roster.Count * MainGamePopulationData.BirthRatePerYear * years;
                int born = (int)Math.Floor(birthAccum + 1e-5f);
                if (born > 0)
                {
                    birthAccum -= born;
                    born = Math.Min(born, Math.Max(0, PopulationTarget - PopulationTotal));
                    born = Math.Min(born, RoomForNewcomers(born));
                    if (born > 0)
                    {
                        for (int k = 0; k < born; k++)
                        {
                            var parent = Roster[(BornOnMars * 5 + k * 3) % Roster.Count];
                            int childGen = Math.Max(2, parent.Generation + 1);
                            AddNewcomer(NeededTrait(k), MainGameData.ColonistSkillRookie, MainGamePopulationData.ComeOfAge, FamilyOf(parent.Name), childGen, bornOnMars: true);
                            BornOnMars++;
                        }
                        bits?.Add($"{born} born and raised on Mars joined the crew (people {PopulationTotal})");
                    }
                }
            }
        }

        /// <summary>Continuous real-time aging helper called daily so colonists age smoothly even without Time Skips.</summary>
        internal void AdvanceColonistAgingYears(float dtYears, List<string> log)
        {
            if (dtYears <= 0f) return;
            ageYearsAccum += dtYears;
            int wholeYears = (int)Math.Floor(ageYearsAccum + 1e-5f);
            if (wholeYears <= 0) return;
            ageYearsAccum -= wholeYears;
            var handed = new List<string>();
            foreach (var c in Roster) AgeAndMaybeHandOver(c, wholeYears, handed);
            foreach (var s in planetSectors)
            {
                if (!s.Founded || s.Index == ActiveCampIndex) continue;
                for (int i = 0; i < s.Crew.Count; i++)
                {
                    var cs = s.Crew[i];
                    var c = ColonistOf(cs, Week);
                    c.Age = cs.age > 0 ? cs.age : MainGamePopulationData.DefaultAge(cs.id);
                    if (!AgeAndMaybeHandOver(c, wholeYears, handed)) { cs.age = c.Age; cs.ageYears = c.Age; continue; }
                    var save = SaveOf(c);
                    save.state = cs.state;
                    save.jobTile = cs.jobTile;
                    s.Crew[i] = save;
                }
            }
            foreach (var h in handed) log?.Add(h);
        }

        /// <summary>Adds <paramref name="years"/>. Past retirement the colonist's next-generation child takes over (looped for multi-decade skips); returns true when at least one handover happened.</summary>
        bool AgeAndMaybeHandOver(MainGameColonist c, int years, List<string> handed)
        {
            if (c.Age <= 0) c.Age = MainGamePopulationData.DefaultAge(c.Id);
            if (c.Generation <= 0) c.Generation = 1;
            c.Age += years;
            c.AgeYears = c.Age;
            if (c.Age < MainGamePopulationData.RetireAge) return false;

            bool any = false;
            while (c.Age >= MainGamePopulationData.RetireAge)
            {
                int overflow = c.Age - MainGamePopulationData.RetireAge;
                string parent = c.Name;
                int parentGen = Math.Max(1, c.Generation);
                var child = NextGenerationOf(c, c.Id, NewName(FamilyOf(c.Name)));
                c.Name = child.Name;
                c.Skill = child.Skill;
                c.Experience = 0;
                // Item 19: the child is a new person and starts with no personal Upgrade Points; the parent's unspent ones are not inherited.
                c.UpgradePoints = 0;
                foreach (var a in RolledAttributes) c.SetAttribute(a, child.GetAttribute(a));
                c.Generation = parentGen + 1;
                c.BornOnMars = true;
                c.Age = Math.Min(MainGamePopulationData.RetireAge - 1, 20 + (c.Id % 9) + overflow);
                c.AgeYears = c.Age;
                Retirements++;
                BornOnMars++;
                handed.Add($"{parent} (Gen {parentGen}) retired; {c.Name} (Gen {c.Generation}, Mars-born) took over as {SkillTitle(c.Skill)} {RoleName(c.Traits)}");
                any = true;
            }
            return any;
        }

        internal void CapturePopulation(MainGameColonySnapshot snap)
        {
            snap.populationSaved = true;
            snap.nextShipWeek = NextShipWeek;
            snap.nextShipDays = NextShipDays;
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
            NextShipDays = snap.populationSaved && snap.nextShipDays >= 0f
                ? snap.nextShipDays
                : (NextShipWeek >= 0 ? Math.Max(1f, (NextShipWeek - Week) * 7f) : -1f);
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
