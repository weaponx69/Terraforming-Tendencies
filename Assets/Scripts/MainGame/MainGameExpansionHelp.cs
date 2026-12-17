using System.Text;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Brian t718u-t720u (2026-12-16): after Keep Playing the Planet Map would not let the player expand, saying only
    /// "Needs 20 Materials" or "research Pressurized Rover first", with no clue how. These lines teach the way: how to earn
    /// Materials, what expanding costs, and the step-by-step path to the pressurized rover. Text only; no rule changes.
    /// </summary>
    public sealed partial class MainGameColony
    {
        static string MatsPerDay(int weekly) => PerDay(weekly);

        /// <summary>Where Materials come from, with what the colony has now.</summary>
        public string MaterialsHowToLine()
        {
            bool mine = MainGameMineExtractor.AnyCompletedMaterialsMineBuilding();
            int reg = RegolithProcessorCount;
            var sb = new StringBuilder("Get Materials from the Deep-Core Mining Laser on the Minerals pad (about ")
                .Append(MatsPerDay(MineHarvestFor())).Append(mine ? " a day, running now)" : " a day)");
            sb.Append(" and a staffed, powered Regolith Processor (about ")
              .Append(MatsPerDay(MainGameData.RegolithProcessorMaterialsPerWeek)).Append(reg > 0 ? " a day, running now)" : " a day, plus iron)");
            if (!mine) sb.Append(". Build or upgrade the Deep-Core");
            if (reg == 0)
            {
                bool card = Unlocked.Contains(MainGameBuildingId.RegolithProcessor);
                sb.Append(mine ? ". " : ", and ").Append(card
                    ? "build a Regolith Processor from your hand"
                    : "research Regolith Processing (Research card, after a Science Lab) to get the Regolith Processor card");
            }
            sb.Append(". They add a little every game hour; hold Space to speed up time.");
            return sb.ToString();
        }

        /// <summary>The next step toward a pressurized rover (or hopper), based on what the colony has.</summary>
        public string VehicleResearchHowTo(MainGameVehicle v)
        {
            var node = NodeForVehicle(v);
            string name = VehicleName(v);
            VehicleCost(v, out int iron, out int mats);
            if (HasVehicle(v)) return $"Your {name} is ready.";
            if (Research != null && Research.IsUnlocked(node))
                return $"The {MainGameResearch.DisplayName(node)} is researched. Next: on the Planet Map, click Build {name} (top left, {iron} iron + {mats} Materials).";
            if (ScienceLabCount == 0)
                return $"To get a {name}: 1) Build a Science Lab from your hand ({MainGameData.ScienceLabMineralCost} Materials), Connect Power to it, and put a Scientist on shift. "
                     + "2) Play the Research card in your hand (it appears once the lab is finished). "
                     + ResearchChainText(node)
                     + $" 4) Then build the {name} on the Planet Map ({iron} iron + {mats} Materials).";
            if (Research != null && Research.Active == node)
                return $"The {MainGameResearch.DisplayName(node)} is being researched ({Research.WeeksRemaining} pts left). Keep a Scientist on shift in the powered Science Lab. When it is done, build the {name} on the Planet Map ({iron} iron + {mats} Materials).";
            return $"To get a {name}: 1) Make sure a Scientist is on shift in the powered Science Lab. "
                 + "2) Play the Research card in your hand. "
                 + ResearchChainText(node)
                 + $" 4) Then build the {name} on the Planet Map ({iron} iron + {mats} Materials).";
        }

        string ResearchChainText(MainGameResearchId node)
        {
            bool sab = Research != null && Research.IsUnlocked(MainGameResearchId.SabatierFuel);
            if (node == MainGameResearchId.Hopper)
            {
                bool rov = Research != null && Research.IsUnlocked(MainGameResearchId.PressurizedRover);
                return (sab ? " 3) " : " 3) In the MOBILITY column, ") + (rov
                    ? "tap Hopper (10 pts, about 20 workdays with one Scientist)."
                    : "tap Pressurized Rover (6 pts, about 12 workdays with one Scientist), then Hopper (10 pts).");
            }
            if (Research != null && Research.Active == MainGameResearchId.SabatierFuel)
                return " 3) Sabatier Fuel is being researched; when it is done, tap Pressurized Rover in the MOBILITY column (6 pts, about 12 workdays with one Scientist).";
            if (!sab)
                return " 3) Tap Sabatier Fuel first (8 pts, about 16 workdays with one Scientist), then Pressurized Rover in the MOBILITY column (6 pts, about 12 workdays).";
            return " 3) Tap Pressurized Rover in the MOBILITY column (6 pts, about 12 workdays with one Scientist).";
        }

        /// <summary>Short reason for the small Found camp button.</summary>
        public string FoundCampShortWhy(int index)
        {
            string why = WhyCannotFoundCamp(index);
            if (why.Length == 0) return why;
            int mats = GetStock(MainGameResourceId.Minerals);
            if (mats < MainGamePlanetData.CampMaterialsCost && why.StartsWith("Needs ") && why.Contains(" Materials (you have"))
                return $"Not enough Materials: need {MainGamePlanetData.CampMaterialsCost}, you have {mats}";
            var v = VehicleFor(index);
            if (!HasVehicle(v) && why.Contains(VehicleName(v)))
            {
                bool researched = Research != null && Research.IsUnlocked(NodeForVehicle(v));
                return researched ? $"Needs a {VehicleName(v)}: build one (top of map)" : $"Needs a {VehicleName(v)}: see the steps at the top";
            }
            return why;
        }

        /// <summary>Long teaching text for the Planet Map detail panel while a new camp cannot be founded.</summary>
        public string ExpansionHelpText(int index)
        {
            if (WhyCannotFoundCamp(index).Length == 0) return "";
            var sb = new StringBuilder();
            int mats = GetStock(MainGameResourceId.Minerals);
            sb.Append("\n<color=#FFD27A><b>HOW TO EXPAND:</b> a new camp costs ").Append(MainGamePlanetData.CampCrew).Append(" idle crew, ")
              .Append(MainGamePlanetData.CampMaterialsCost).Append(" Materials (you have ").Append(mats).Append(") and ")
              .Append(MainGamePlanetData.CampRationsPacked).Append(" rations to pack (you have ").Append(AvailableRations).Append(").</color>");
            if (mats < MainGamePlanetData.CampMaterialsCost || GetStock(MainGameResourceId.Iron) < MainGameMobilityData.RoverIronCost)
                sb.Append("\n<size=90%>").Append(MaterialsHowToLine()).Append("</size>");
            var v = VehicleFor(index);
            if (!HasVehicle(v))
                sb.Append("\n<size=90%>").Append(VehicleResearchHowTo(v)).Append("</size>");
            return sb.ToString();
        }

        /// <summary>Guidance box lines for the post-contract chapter while the colony has not expanded yet.</summary>
        public void AppendExpansionGuide(StringBuilder sb)
        {
            if (!TerraformChapterActive || FoundedCampCount > 1) return;
            int mats = GetStock(MainGameResourceId.Minerals);
            sb.Append("DO THIS: Expand to a new camp on the Planet Map (top right). It costs ")
              .Append(MainGamePlanetData.CampCrew).Append(" idle crew, ").Append(MainGamePlanetData.CampMaterialsCost)
              .Append(" Materials (you have ").Append(mats).Append(") and ").Append(MainGamePlanetData.CampRationsPacked)
              .Append(" rations (you have ").Append(AvailableRations).AppendLine(").");
            if (mats < MainGamePlanetData.CampMaterialsCost) sb.AppendLine(MaterialsHowToLine());
            var v = MainGameVehicle.PressurizedRover;
            if (!HasVehicle(v)) sb.AppendLine(VehicleResearchHowTo(v));
        }

        /// <summary>The note shown right after Keep Playing opens the Planet Map.</summary>
        public string ContinueTeachingNote()
        {
            var sb = new StringBuilder("Welcome to terraforming. ");
            sb.Append("To expand, pick a neighboring sector on the Planet Map. ");
            AppendExpansionGuideShort(sb);
            return sb.ToString();
        }

        void AppendExpansionGuideShort(StringBuilder sb)
        {
            int mats = GetStock(MainGameResourceId.Minerals);
            sb.Append("A new camp costs ").Append(MainGamePlanetData.CampMaterialsCost).Append(" Materials (you have ").Append(mats)
              .Append("), ").Append(MainGamePlanetData.CampCrew).Append(" idle crew and ").Append(MainGamePlanetData.CampRationsPacked).Append(" rations. ");
            if (mats < MainGamePlanetData.CampMaterialsCost) sb.Append(MaterialsHowToLine()).Append(' ');
            if (!HasRover) sb.Append(VehicleResearchHowTo(MainGameVehicle.PressurizedRover));
            sb.Append(" The steps are also in the GUIDE box and on the Planet Map.");
        }
    }
}
