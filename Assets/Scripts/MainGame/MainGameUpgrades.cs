using System;
using System.Collections.Generic;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Personal experience, skill upgrades, and finished-building upgrades (Brian t615u / t615s2250).
    /// Building upgrades cost Materials from the colony pile and XP from one colonist the player picks.
    /// </summary>
    public sealed partial class MainGameColony
    {
        readonly List<string> pendingUpgradeJunctures = new();
        readonly HashSet<string> offeredUpgradeJunctures = new();

        /// <summary>Materials-mine upgrade tier (0–2). Ice Aquifer harvest and Command Post seats are never raised.</summary>
        public int DeepCoreUpgradeTier { get; private set; }

        public bool HasPendingUpgradeJuncture => pendingUpgradeJunctures.Count > 0;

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
        }

        public static string JunctureTitle(string id)
        {
            return id switch
            {
                "prologue:2" => "Upgrade — first Ice Aquifer is online",
                "prologue:3" => "Upgrade — air and the Deep-Core are online",
                "prologue:4" => "Upgrade — 20 beds are ready",
                "prologue:5" => "Upgrade — second ice and storm power",
                "prologue:6" => "Upgrade — the contract is held",
                "terraform:air" => "Upgrade — air pressure has reached 0.30 atm",
                "terraform:warmth" => "Upgrade — the planet has reached 0°C",
                "terraform:water" => "Upgrade — liquid water has reached 5%",
                "terraform:plants" => "Upgrade — the first outdoor plants are growing",
                _ => string.IsNullOrEmpty(id) ? "Upgrade" : "Upgrade — " + id
            };
        }

        void CreditExperience()
        {
            foreach (var c in Roster)
            {
                int gain = ExperienceForWeek(c);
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

        public bool TryUpgradeSkill(MainGameColonist who, out string note)
        {
            note = "";
            if (who == null || !Roster.Contains(who))
            {
                note = "No colonist selected.";
                return false;
            }
            int skill = ClampedSkill(who);
            int cost = MainGameData.SkillUpgradeXpCost(skill);
            if (cost <= 0)
            {
                note = $"{who.FirstName} is already an Expert.";
                return false;
            }
            if (who.Experience < cost)
            {
                note = $"{who.FirstName} needs {cost} XP (has {who.Experience}).";
                return false;
            }
            who.Experience -= cost;
            who.Skill = skill + 1;
            string title = SkillTitle(who.Skill);
            string article = title == "Expert" ? "an" : "a";
            note = $"{who.FirstName} is now {article} {title} {RoleName(who.Traits)}.";
            RememberUpgradeNote(note);
            return true;
        }

        public bool TryUpgradeBuilding(int tile, MainGameColonist investor, out string note)
        {
            note = "";
            if (!BuildingUpgradesUnlocked)
            {
                note = "Building upgrades unlock after 20 beds are ready.";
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
                        ? "Command Post seats are not upgraded."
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
            return ApplyBuildingUpgrade(t, investor, MainGameData.Get(t.Building).DisplayName, out note);
        }

        public bool TryUpgradeDeepCore(MainGameColonist investor, out string note)
        {
            note = "";
            if (!BuildingUpgradesUnlocked)
            {
                note = "Building upgrades unlock after 20 beds are ready.";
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
            if (!TryPayUpgrade(investor, DeepCoreUpgradeTier, out note)) return false;
            int before = MineHarvestFor();
            DeepCoreUpgradeTier++;
            note = $"Deep-Core Mining Laser upgraded: {before} → {MineHarvestFor()} Materials a shift.";
            RememberUpgradeNote(note);
            return true;
        }

        bool ApplyBuildingUpgrade(MainGameTile t, MainGameColonist investor, string name, out string note)
        {
            note = "";
            if (t.UpgradeTier >= MainGameData.BuildingUpgradeTierCap)
            {
                note = $"{name} is already at tier II.";
                return false;
            }
            if (!TryPayUpgrade(investor, t.UpgradeTier, out note)) return false;
            string before = BuildingEffectLine(t);
            t.UpgradeTier++;
            string after = BuildingEffectLine(t);
            note = $"{name} upgraded: {before} → {after}.";
            RememberUpgradeNote(note);
            return true;
        }

        bool TryPayUpgrade(MainGameColonist investor, int tier, out string note)
        {
            note = "";
            if (investor == null || !Roster.Contains(investor))
            {
                note = "Pick a colonist to spend experience on this upgrade.";
                return false;
            }
            int mats = MainGameData.BuildingUpgradeMaterialsCost(tier);
            int xp = MainGameData.BuildingUpgradeXpCost(tier);
            if (mats <= 0 || xp <= 0)
            {
                note = "That upgrade is already at the top tier.";
                return false;
            }
            int have = GetStock(MainGameResourceId.Minerals);
            if (have < mats)
            {
                note = $"Need {mats} Materials (have {have}).";
                return false;
            }
            if (investor.Experience < xp)
            {
                note = $"{investor.FirstName} needs {xp} XP (has {investor.Experience}).";
                return false;
            }
            if (!TrySpendStock(MainGameResourceId.Minerals, mats))
            {
                note = $"Need {mats} Materials (have {have}).";
                return false;
            }
            investor.Experience -= xp;
            return true;
        }

        void RememberUpgradeNote(string note)
        {
            LastUpgradeNote = string.IsNullOrEmpty(LastUpgradeNote) ? note : LastUpgradeNote + " " + note;
        }

        /// <summary>Prefer the colonist who works this pad, otherwise the one with the most XP who can afford the cost.</summary>
        public MainGameColonist DefaultUpgradeInvestor(int tile, int xpCost)
        {
            MainGameColonist bestWorked = null, bestAny = null;
            foreach (var c in Roster)
            {
                if (c.Experience < xpCost) continue;
                if (bestAny == null || c.Experience > bestAny.Experience
                    || (c.Experience == bestAny.Experience && c.Id < bestAny.Id))
                    bestAny = c;
                bool worked = c.JobTile == tile || c.LastWorkedTile == tile;
                if (!worked) continue;
                if (bestWorked == null || c.Experience > bestWorked.Experience
                    || (c.Experience == bestWorked.Experience && c.Id < bestWorked.Id))
                    bestWorked = c;
            }
            return bestWorked ?? bestAny;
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
            return air + MainGameData.OxygenUpgradeAir * ClampedTier(t.UpgradeTier);
        }

        public int BedsFor(MainGameTile t)
        {
            int beds = MainGameData.Get(t.Building).Beds;
            if (t.Building != MainGameBuildingId.Habitat) return beds;
            return beds + MainGameData.HabitatUpgradeBeds * ClampedTier(t.UpgradeTier);
        }

        public int PowerFor(MainGameTile t)
        {
            int power = MainGameData.Get(t.Building).PowerOutput;
            if (t.Building != MainGameBuildingId.Solar && t.Building != MainGameBuildingId.WindTurbine)
                return power;
            return power + MainGameData.PowerUpgradeOutput * ClampedTier(t.UpgradeTier);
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
                MainGameBuildingId.Oxygen => $"{OxygenProducedFor(t)} air a shift (ice use stays {IceConsumedFor(t)})",
                _ => "tier " + t.UpgradeTier
            };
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
                    .Append(c.Experience).AppendLine(" XP");
            }
        }
    }
}
