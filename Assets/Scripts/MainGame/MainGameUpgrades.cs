using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Personal experience, Upgrade Points, colonist attributes, skill training, and finished-building upgrades.
    /// Item 10 (Brian t615u / t615s2250), superseded in part by item 13 (Brian t643u, 2026-12-02):
    /// each Upgrade screen awards Upgrade Points; points pay for training (on-the-job XP gives a discount),
    /// attributes, and building upgrades (points + Materials, no colonist XP payer). Unspent points bank.
    /// Item 19 (Brian t695u, 2026-12-03): training and attribute raises now use each colonist's OWN points
    /// (<see cref="MainGameColonist.UpgradePoints"/>); <see cref="UpgradePoints"/> is the colony building pool only.
    /// </summary>
    public sealed partial class MainGameColony
    {
        readonly List<string> pendingUpgradeJunctures = new();
        readonly HashSet<string> offeredUpgradeJunctures = new();

        /// <summary>Materials-mine upgrade tier (0–2). Ice Aquifer harvest and Command Post seats are never raised.</summary>
        public int DeepCoreUpgradeTier { get; private set; }

        public bool HasPendingUpgradeJuncture => pendingUpgradeJunctures.Count > 0;

        /// <summary>
        /// The colony BUILDING pool (item 13; item 19 split it from colonist points). Earned per Upgrade screen, carried over
        /// until spent on building upgrades, reset on a new landing. Shared by all camps.
        /// </summary>
        public int UpgradePoints { get; private set; }
        readonly Dictionary<string, int> upgradePointAwards = new();

        /// <summary>Points a juncture awards: prologue screens 2, terraform rounds (and later round hooks) 3. Rates TBD.</summary>
        public static int UpgradePointsForJuncture(string id)
        {
            if (string.IsNullOrEmpty(id)) return 0;
            return id.StartsWith("prologue:", StringComparison.Ordinal)
                ? MainGameData.UpgradePointsPrologueScreen
                : MainGameData.UpgradePointsTerraformScreen;
        }

        /// <summary>Points that this juncture added when it was queued (0 if unknown).</summary>
        public int UpgradePointsAwardedFor(string id) =>
            id != null && upgradePointAwards.TryGetValue(id, out int n) ? n : 0;

        public void DebugSetUpgradePoints(int points) => UpgradePoints = Math.Max(0, points);

        /// <summary>Test and playtest hook: set one colonist's own points.</summary>
        public void DebugSetColonistPoints(MainGameColonist who, int points)
        {
            if (who != null) who.UpgradePoints = Math.Max(0, points);
        }

        /// <summary>Test and playtest hook: give every colonist in this camp the same personal points.</summary>
        public void DebugSetCrewUpgradePoints(int points)
        {
            foreach (var c in Roster) c.UpgradePoints = Math.Max(0, points);
        }

        /// <summary>Personal points held by everybody, here and at the other camps (item 19).</summary>
        public int CrewUpgradePointsTotal()
        {
            int n = 0;
            foreach (var c in Roster) n += c.UpgradePoints;
            foreach (var s in planetSectors)
                if (s.Founded && s.Index != ActiveCampIndex)
                    foreach (var cs in s.Crew) n += Math.Max(0, cs.upgradePoints);
            return n;
        }

        public string PeekPendingUpgradeJuncture() =>
            pendingUpgradeJunctures.Count > 0 ? pendingUpgradeJunctures[0] : "";

        public bool BuildingUpgradesUnlocked =>
            MainGameStep >= MainGameData.BuildingUpgradeUnlockStep;

        /// <summary>
        /// Queue an upgrade screen. Used after locked prologue steps 1–5 complete (ids prologue:2–6)
        /// and as the hook for later story milestones once those are approved.
        /// </summary>
        public void EnqueueUpgradeJuncture(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (offeredUpgradeJunctures.Contains(id)) return;
            if (pendingUpgradeJunctures.Contains(id)) return;
            pendingUpgradeJunctures.Add(id);
            // Item 13: reaching an Upgrade screen is the reward. Points are added once, when the screen is queued.
            int award = UpgradePointsForJuncture(id);
            upgradePointAwards[id] = award;
            // Item 19: the colony building pool earns the screen's award, and so does every living colonist (their own points).
            UpgradePoints += award;
            foreach (var c in Roster) c.UpgradePoints += award;
            // Colonists at the other camps earn it too; they keep it until you visit.
            foreach (var s in planetSectors)
            {
                if (!s.Founded || s.Index == ActiveCampIndex) continue;
                foreach (var cs in s.Crew) cs.upgradePoints += award;
            }
        }

        public void AcknowledgeUpgradeJuncture()
        {
            if (pendingUpgradeJunctures.Count == 0) return;
            string id = pendingUpgradeJunctures[0];
            pendingUpgradeJunctures.RemoveAt(0);
            offeredUpgradeJunctures.Add(id);
        }

        internal void ClearUpgradeJunctures()
        {
            pendingUpgradeJunctures.Clear();
            offeredUpgradeJunctures.Clear();
            upgradePointAwards.Clear();
            UpgradePoints = 0;
            foreach (var c in Roster) c.UpgradePoints = 0;
            ResetRoundVote();
        }

        public static string JunctureTitle(string id)
        {
            return id switch
            {
                "prologue:2" => "Upgrade — first Ice Aquifer is online",
                "prologue:3" => "Upgrade — air and the Deep-Core are online",
                "prologue:4" => "Upgrade — " + MainGameData.BedsGoal + " beds are ready",
                "prologue:5" => "Upgrade — second ice and storm power",
                "prologue:6" => "Upgrade — the contract is held",
                "terraform:air" => "Upgrade — air pressure has reached 0.30 atm",
                "terraform:warmth" => "Upgrade — the planet has reached 0°C",
                "terraform:water" => "Upgrade — liquid water has reached 5%",
                "terraform:plants" => MainGameRealisticPlanetData.Enabled ? "Upgrade — the first outdoor plants" : "Upgrade — 5°C and the first outdoor plants",
                _ => string.IsNullOrEmpty(id) ? "Upgrade"
                    : TerraformGoalTitle(id) is string goal ? "Upgrade — " + goal
                    : "Upgrade — " + id
            };
        }

        void CreditExperience()
        {
            foreach (var c in Roster)
            {
                int gain = Slice("xp:" + c.Id, ExperienceForWeek(c));
                if (gain > 0) c.Experience += gain;
                if (c.JobTile >= 0) c.LastWorkedTile = c.JobTile;
            }
        }

        int ExperienceForWeek(MainGameColonist c)
        {
            if (c == null) return 0;
            if (c.State == ColonistState.Operating)
            {
                if (c.JobTile >= 0 && c.JobTile < Board.Tiles.Count
                    && Board.At(c.JobTile).Building == MainGameBuildingId.Greenhouse
                    && !c.Has(ColonistTrait.Grower))
                    return MainGameData.ExperienceLaborWeek;
                if (MatchingShift(c)) return MainGameData.ExperienceShiftWeek;
                return MainGameData.ExperienceLaborWeek;
            }
            if (c.State == ColonistState.Researching)
                return c.Has(ColonistTrait.Scientist)
                    ? MainGameData.ExperienceShiftWeek
                    : MainGameData.ExperienceLaborWeek;
            if (c.State == ColonistState.Building
                || c.State == ColonistState.Surveying
                || c.State == ColonistState.SuitingUp)
                return MainGameData.ExperienceLaborWeek;
            return 0;
        }

        bool MatchingShift(MainGameColonist c)
        {
            if (c.JobTile < 0 || c.JobTile >= Board.Tiles.Count) return false;
            var id = Board.At(c.JobTile).Building;
            if (id == MainGameBuildingId.Oxygen) return c.Has(ColonistTrait.Engineer);
            if (id == MainGameBuildingId.Greenhouse) return c.Has(ColonistTrait.Grower);
            return false;
        }

        /// <summary>
        /// Upgrade Points to train this colonist one skill step (0 at Expert). If their on-the-job XP has reached
        /// the old threshold (5 / 8 / 14), one point comes off and that XP is used up when they train.
        /// </summary>
        public static int SkillTrainPrice(MainGameColonist who, out bool xpDiscount)
        {
            xpDiscount = false;
            if (who == null) return 0;
            int skill = ClampedSkill(who);
            int cost = MainGameData.SkillTrainPointCost(skill);
            if (cost <= 0) return 0;
            int xpNeed = MainGameData.SkillUpgradeXpCost(skill);
            if (xpNeed > 0 && who.Experience >= xpNeed)
            {
                xpDiscount = true;
                cost = Math.Max(1, cost - MainGameData.SkillTrainXpDiscount);
            }
            return cost;
        }

        public bool TryUpgradeSkill(MainGameColonist who, out string note)
        {
            note = "";
            if (who == null || !Roster.Contains(who))
            {
                note = "No colonist selected.";
                return false;
            }
            int skill = ClampedSkill(who);
            if (MainGameData.SkillTrainPointCost(skill) <= 0)
            {
                note = $"{who.FirstName} is already an Expert.";
                return false;
            }
            int price = SkillTrainPrice(who, out bool discount);
            if (who.UpgradePoints < price)
            {
                note = $"Training {who.FirstName} needs {price} Upgrade Point{(price == 1 ? "" : "s")} ({who.FirstName} has {who.UpgradePoints}).";
                return false;
            }
            who.UpgradePoints -= price;
            if (discount) who.Experience -= MainGameData.SkillUpgradeXpCost(skill);
            who.Skill = skill + 1;
            string title = SkillTitle(who.Skill);
            string article = title == "Expert" ? "an" : "a";
            note = $"{who.FirstName} is now {article} {title} {RoleName(who.Traits)}.";
            RememberUpgradeNote(note);
            return true;
        }

        public static int ClampedAttribute(int value) =>
            Math.Clamp(value, MainGameData.AttributeMin, MainGameData.AttributeMax);

        public static string AttributeShort(ColonistAttribute a) => a switch
        {
            ColonistAttribute.Endurance => "End",
            ColonistAttribute.Temperament => "Tem",
            ColonistAttribute.Sociability => "Soc",
            ColonistAttribute.Resilience => "Res",
            ColonistAttribute.Curiosity => "Cur",
            _ => "Skill"
        };

        /// <summary>The five 1–5 attributes (Skill is trained separately).</summary>
        public static readonly ColonistAttribute[] RolledAttributes =
        {
            ColonistAttribute.Endurance, ColonistAttribute.Temperament, ColonistAttribute.Sociability,
            ColonistAttribute.Resilience, ColonistAttribute.Curiosity
        };

        /// <summary>Upgrade Points to raise this attribute one step (0 at 5). Skill uses <see cref="SkillTrainPrice"/>.</summary>
        public static int AttributeRaisePrice(MainGameColonist who, ColonistAttribute a)
        {
            if (who == null) return 0;
            if (a == ColonistAttribute.Skill) return SkillTrainPrice(who, out _);
            return MainGameData.AttributeRaisePointCost(ClampedAttribute(who.GetAttribute(a)));
        }

        public bool TryRaiseAttribute(MainGameColonist who, ColonistAttribute a, out string note)
        {
            if (a == ColonistAttribute.Skill) return TryUpgradeSkill(who, out note);
            note = "";
            if (who == null || !Roster.Contains(who))
            {
                note = "No colonist selected.";
                return false;
            }
            int v = ClampedAttribute(who.GetAttribute(a));
            int price = MainGameData.AttributeRaisePointCost(v);
            if (price <= 0)
            {
                note = $"{who.FirstName}'s {a} is already {MainGameData.AttributeMax}.";
                return false;
            }
            if (who.UpgradePoints < price)
            {
                note = $"Raising {who.FirstName}'s {a} needs {price} Upgrade Point{(price == 1 ? "" : "s")} ({who.FirstName} has {who.UpgradePoints}).";
                return false;
            }
            who.UpgradePoints -= price;
            who.SetAttribute(a, v + 1);
            note = $"{who.FirstName}'s {a} is now {v + 1}.";
            RememberUpgradeNote(note);
            return true;
        }

        /// <summary>
        /// Roll the five attributes at arrival (item 13). Deterministic per colonist (id, type, name) so runs and
        /// tests repeat. Each starts at 3, moves −1 / 0 / +1 (25% / 50% / 25%), and the type's leaning gets +1.
        /// Leanings: Builder and Hauler → Endurance; Engineer → Resilience (their Skill lean is the Trained start);
        /// Scientist and Surveyor → Curiosity; Grower and Generalist → Temperament. Rates TBD.
        /// </summary>
        public static void RollAttributes(MainGameColonist c)
        {
            if (c == null) return;
            int seed = c.Id * 7919 + (int)c.Traits * 104729;
            if (!string.IsNullOrEmpty(c.Name))
                foreach (char ch in c.Name) seed = unchecked(seed * 31 + ch);
            var rng = new Random(seed);
            foreach (var a in RolledAttributes)
            {
                int r = rng.Next(4);
                int v = MainGameData.AttributeNeutral + (r == 0 ? -1 : r == 3 ? 1 : 0);
                c.SetAttribute(a, v);
            }
            var lean = LeaningFor(c.Traits);
            if (lean != ColonistAttribute.Skill)
                c.SetAttribute(lean, c.GetAttribute(lean) + 1);
        }

        public static ColonistAttribute LeaningFor(ColonistTrait traits)
        {
            if ((traits & (ColonistTrait.Builder | ColonistTrait.Hauler)) != 0) return ColonistAttribute.Endurance;
            if ((traits & ColonistTrait.Engineer) != 0) return ColonistAttribute.Resilience;
            if ((traits & (ColonistTrait.Scientist | ColonistTrait.Surveyor)) != 0) return ColonistAttribute.Curiosity;
            if ((traits & (ColonistTrait.Grower | ColonistTrait.Generalist)) != 0) return ColonistAttribute.Temperament;
            return ColonistAttribute.Skill;
        }

        /// <summary>
        /// Hook for the approved 12-year generational skip (PK section J). NOT CALLED YET: the time skip is not
        /// built. The child keeps the parent's type and taught skill level (approved, no drop) and starts each
        /// attribute halfway between a fresh roll and the parent's value (item 13 recommendation).
        /// </summary>
        public static MainGameColonist NextGenerationOf(MainGameColonist parent, int id, string name)
        {
            if (parent == null) return null;
            var child = new MainGameColonist
            {
                Id = id,
                Name = name,
                Traits = parent.Traits,
                Morale = parent.Morale,
                Skill = ClampedSkill(parent),
                UpgradePoints = 0 // item 19: a new person starts with none; the parent's unspent points are not inherited
            };
            RollAttributes(child);
            foreach (var a in RolledAttributes)
            {
                int mid = (int)Math.Round((child.GetAttribute(a) + ClampedAttribute(parent.GetAttribute(a))) / 2.0,
                    MidpointRounding.AwayFromZero);
                child.SetAttribute(a, mid);
            }
            return child;
        }

        static int ResilienceSickBias(MainGameColonist c) =>
            (ClampedAttribute(c.Resilience) - MainGameData.AttributeNeutral) * MainGameData.ResilienceSickBias;

        /// <summary>Temperament and Sociability adjust this shift's pending morale (item 13; rates TBD).</summary>
        void ApplyAttributeMoods()
        {
            bool domesFull = CountFinished(MainGameBuildingId.Habitat) > 0 && TotalBeds() <= Colonists;
            foreach (var c in Roster)
            {
                int tem = ClampedAttribute(c.Temperament) - MainGameData.AttributeNeutral;
                if (c.PendingMorale < 0 && tem != 0)
                    c.PendingMorale = Math.Min(0, c.PendingMorale + Slice("tem:" + c.Id, tem * MainGameData.TemperamentMoraleStep));

                int soc = ClampedAttribute(c.Sociability) - MainGameData.AttributeNeutral;
                if (soc != 0 && c.CommonsDayOff)
                    c.PendingMorale += Slice("soc:" + c.Id, soc * MainGameData.SociabilityMoraleStep);
                else if (soc < 0 && domesFull)
                    c.PendingMorale += Slice("soc:" + c.Id, soc * MainGameData.SociabilityMoraleStep);
            }
        }

        /// <summary>Research percent from curious researchers this shift (item 13; rate TBD).</summary>
        int CuriosityResearchBonus()
        {
            int pct = 0;
            foreach (var c in Roster)
            {
                if (c.State != ColonistState.Researching) continue;
                int cur = ClampedAttribute(c.Curiosity) - MainGameData.AttributeNeutral;
                if (cur > 0) pct += cur * MainGameData.CuriosityResearchPercent;
            }
            return pct;
        }

        public bool TryUpgradeBuilding(int tile, out string note)
        {
            note = "";
            if (!BuildingUpgradesUnlocked)
            {
                note = "Building upgrades unlock after " + MainGameData.BedsGoal + " beds are ready.";
                return false;
            }
            if (tile < 0 || tile >= Board.Tiles.Count)
            {
                note = "No building selected.";
                return false;
            }
            var t = Board.At(tile);
            if (t.Broken || t.Building == MainGameBuildingId.None
                || !MainGameData.IsUpgradableBuilding(t.Building))
            {
                note = t.Building == MainGameBuildingId.Aquifer
                    ? "The Ice Aquifer harvest is not upgraded."
                    : t.Building == MainGameBuildingId.CommandPost
                        ? "Command Post seats are not upgraded. It's our Starship lander — its ship bunks count as beds (12 from landing, 6 more for each Crew Quarters bay you fit)."
                        : "That building cannot be upgraded.";
                return false;
            }
            foreach (var s in Board.Sites)
            {
                if (s.Tile == tile)
                {
                    note = "Wait until construction finishes.";
                    return false;
                }
            }
            return ApplyBuildingUpgrade(t, MainGameData.Get(t.Building).DisplayName, out note);
        }

        public bool TryUpgradeDeepCore(out string note)
        {
            note = "";
            if (!BuildingUpgradesUnlocked)
            {
                note = "Building upgrades unlock after " + MainGameData.BedsGoal + " beds are ready.";
                return false;
            }
            if (!HasFinishedMaterialsMine())
            {
                note = "Build a Deep-Core Mining Laser first.";
                return false;
            }
            if (DeepCoreUpgradeTier >= MainGameData.BuildingUpgradeTierCap)
            {
                note = "The Deep-Core Mining Laser is already at tier II.";
                return false;
            }
            if (!TryPayUpgrade(DeepCoreUpgradeTier, out note)) return false;
            int before = MineHarvestFor();
            DeepCoreUpgradeTier++;
            note = $"Deep-Core Mining Laser upgraded: {MainGameColony.PerDay(before)} → {MainGameColony.PerDay(MineHarvestFor())} Materials a day.";
            RememberUpgradeNote(note);
            return true;
        }

        bool ApplyBuildingUpgrade(MainGameTile t, string name, out string note)
        {
            note = "";
            if (t.UpgradeTier >= MainGameData.BuildingUpgradeTierCap)
            {
                note = $"{name} is already at tier II.";
                return false;
            }
            if (!TryPayUpgrade(t.UpgradeTier, out note)) return false;
            string before = BuildingEffectLine(t);
            t.UpgradeTier++;
            string after = BuildingEffectLine(t);
            note = $"{name} upgraded: {before} → {after}.";
            RememberUpgradeNote(note);
            return true;
        }

        /// <summary>Item 13: building upgrades cost Upgrade Points plus colony Materials (6 then 10). No colonist pays XP.</summary>
        bool TryPayUpgrade(int tier, out string note)
        {
            note = "";
            int mats = MainGameData.BuildingUpgradeMaterialsCost(tier);
            int pts = MainGameData.BuildingUpgradePointCost(tier);
            if (mats <= 0 || pts <= 0)
            {
                note = "That upgrade is already at the top tier.";
                return false;
            }
            if (UpgradePoints < pts)
            {
                note = $"Need {pts} Upgrade Points for buildings (the colony building pool has {UpgradePoints}).";
                return false;
            }
            int have = GetStock(MainGameResourceId.Minerals);
            if (have < mats || !TrySpendStock(MainGameResourceId.Minerals, mats))
            {
                note = $"Need {mats} Materials (have {have}).";
                return false;
            }
            UpgradePoints -= pts;
            return true;
        }

        void RememberUpgradeNote(string note)
        {
            LastUpgradeNote = string.IsNullOrEmpty(LastUpgradeNote) ? note : LastUpgradeNote + " " + note;
        }

        public int IceConsumedFor(MainGameTile t)
        {
            if (t == null) return MainGameData.Get(MainGameBuildingId.Oxygen).IceConsumedPerWeek;
            return MainGameData.Get(MainGameBuildingId.Oxygen).IceConsumedPerWeek;
        }

        public int OxygenProducedFor(MainGameTile t)
        {
            int air = MainGameData.Get(MainGameBuildingId.Oxygen).OxygenProducedPerWeek;
            if (t == null || t.Building != MainGameBuildingId.Oxygen) return air;
            air += MainGameData.OxygenUpgradeAir * ClampedTier(t.UpgradeTier);
            // Breakdown decision events: jury-rigged processors make half air.
            if (t.Bypassed) air = (int)System.Math.Floor(air * BreakdownBypassOutput);
            return air;
        }

        public int BedsFor(MainGameTile t)
        {
            if (t.Building == MainGameBuildingId.CommandPost) return ShipBunks(); // PK 30 (c): ship bunks count as beds
            int beds = MainGameData.Get(t.Building).Beds;
            if (t.Building == MainGameBuildingId.Habitat)
                beds += MainGameData.HabitatUpgradeBeds * ClampedTier(t.UpgradeTier);
            // Breakdown decision events: a jury-rigged habitat keeps half its beds.
            if (t.Bypassed) beds = (int)System.Math.Floor(beds * BreakdownBypassOutput);
            return beds;
        }

        public int PowerFor(MainGameTile t)
        {
            // PK 32 (b): a scrammed reactor makes nothing until an Engineer restarts it.
            if (t.ScramLeft > 0 && MainGameColony.IsReactor(t.Building)) return 0;
            int power = MainGameData.Get(t.Building).PowerOutput;
            if (t.Building == MainGameBuildingId.CommandPost)
                power += CorporateAuxiliaryPowerKw; // M87: Corporate Auxiliary Power Cores & Relay Nodes
            if (t.Building == MainGameBuildingId.Solar || t.Building == MainGameBuildingId.WindTurbine)
                power += MainGameData.PowerUpgradeOutput * ClampedTier(t.UpgradeTier);
            // Breakdown decision events: a jury-rigged generator makes half power until fully repaired.
            if (t.Bypassed) power = (int)System.Math.Floor(power * BreakdownBypassOutput);
            return power;
        }

        public int CommonsSeatsFor(MainGameTile t) =>
            MainGameData.CommonsRestSeats + MainGameData.CommonsUpgradeSeats * ClampedTier(t.UpgradeTier);

        public int MineHarvestFor() =>
            MainGameData.MineHarvestPerWeek + MainGameData.MineUpgradeMaterials * ClampedTier(DeepCoreUpgradeTier);

        int MineHarvestWanted(MainGameResourceId type) =>
            type == MainGameResourceId.Minerals ? MineHarvestFor() : MainGameData.MineHarvestPerWeek;

        static int ClampedTier(int tier) => Math.Clamp(tier, 0, MainGameData.BuildingUpgradeTierCap);

        public string BuildingEffectLine(MainGameTile t)
        {
            if (t == null) return "";
            return t.Building switch
            {
                MainGameBuildingId.Greenhouse => $"{MainGameData.GreenhouseRationsPerWeek + MainGameData.GreenhouseUpgradeMeals * ClampedTier(t.UpgradeTier)} meals at the Trained baseline",
                MainGameBuildingId.Habitat => $"{BedsFor(t)} beds",
                MainGameBuildingId.Commons => $"{CommonsSeatsFor(t)} day-off seats",
                MainGameBuildingId.Solar or MainGameBuildingId.WindTurbine => $"{PowerFor(t)} power",
                MainGameBuildingId.Oxygen => $"{MainGameColony.PerDay(OxygenProducedFor(t))} air a day (ice use stays {MainGameColony.PerDay(IceConsumedFor(t))} a day)",
                MainGameBuildingId.WasteRecycler => $"+{MainGameData.WasteRecyclerPerDay} waste a day while powered", // PK item 67
                MainGameBuildingId.ModerateHeater => MainGameRealisticPlanetData.Enabled ? $"+{1 + Math.Clamp(t.UpgradeTier, 0, MainGameData.BuildingUpgradeTierCap)} Satisfaction a week while powered ({MainGameData.ModerateHeaterPowerKw} kW)" : $"+{ModerateHeaterHeatFor(t):0.0}°C warming target while powered ({MainGameData.ModerateHeaterPowerKw} kW)", // M85
                MainGameBuildingId.WaterPump => MainGameRealisticPlanetData.Enabled ? $"+{12 + 6 * Math.Clamp(t.UpgradeTier, 0, MainGameData.BuildingUpgradeTierCap)} camp water a week while staffed & powered" : $"+{WaterPumpMeltFor(t):0.00}% meltwater/shift while staffed & powered", // M86
                MainGameBuildingId.Hydroponics => $"{MainGameData.HydroponicsRationsPerWeek + MainGameData.HydroponicsUpgradeMeals * ClampedTier(t.UpgradeTier)} meals/wk at Trained baseline ({MainGameData.HydroponicsPowerKw} kW, {MainGameData.HydroponicsWaterPerWeek} water/wk)",
                MainGameBuildingId.OutdoorFarm => $"{MainGameData.OutdoorFarmRationsPerWeek + MainGameData.OutdoorFarmUpgradeMeals * ClampedTier(t.UpgradeTier)} meals at Trained baseline (0 kW{(MainGameRealisticPlanetData.Enabled ? "" : $", +{MainGameData.OutdoorFarmPlantCoverPerYear:0.00}% plants/yr")})", // HGW-340
                _ => "tier " + t.UpgradeTier
            };
        }

        /// <summary>Short "End 4 Cur 4" line of the colonist's highest attributes (ties by list order).</summary>
        public static string TopAttributes(MainGameColonist c, int count)
        {
            if (c == null || count <= 0) return "";
            var order = new List<ColonistAttribute>(RolledAttributes);
            order.Sort((x, y) =>
            {
                int vx = ClampedAttribute(c.GetAttribute(x)), vy = ClampedAttribute(c.GetAttribute(y));
                return vx != vy ? vy.CompareTo(vx) : ((int)x).CompareTo((int)y);
            });
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < Math.Min(count, order.Count); i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(AttributeShort(order[i])).Append(' ').Append(ClampedAttribute(c.GetAttribute(order[i])));
            }
            return sb.ToString();
        }

        void AppendCrewSkills(System.Text.StringBuilder sb)
        {
            if (Roster.Count == 0) return;
            sb.AppendLine("SKILLS");
            foreach (var c in Roster)
            {
                sb.Append(c.FirstName).Append(" · ")
                    .Append(SkillTitle(ClampedSkill(c))).Append(' ')
                    .Append(RoleName(c.Traits)).Append(" · ")
                    .Append(c.Experience).Append(" XP · ")
                    .AppendLine(TopAttributes(c, 2));
            }
        }
    }
}
