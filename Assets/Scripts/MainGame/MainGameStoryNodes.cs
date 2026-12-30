using System;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Guided story-node plan, Slice 3 (Brian t1555u): each Upgrade experience window is a story node on the one
    /// storyline to a terraformed Mars. Display only: recap of the finished section, a story beat, and a "Next:" line
    /// taken from the same objective text the DO THIS bar uses. No awards, goal order, unlocks or research locks change.
    /// </summary>
    public sealed partial class MainGameColony
    {
        public string StoryNodeBlock(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            string recap = StoryNodeRecap(id);
            string beat = StoryNodeBeat(id);
            bool shortPower = id == "prologue:5" && (GetPowerSummary().ColonyShortKw > 0 || ProjectedLoadKw() > ProjectedSupplyKw() - GeneratorKwUnderConstruction());
            if (shortPower)
            {
                recap = "The second ice field is drilled and the Atmosphere Processor has storm power.";
                beat = "More water is flowing, but the camp still needs more power before the storm.";
            }
            string next = StoryNodeNext(id);
            string panels = StoryNodePanels(id);
            string s = "<b>Section recap:</b> " + recap + "\n<i>" + beat + "</i>\n<b>Next:</b> " + next;
            if (!string.IsNullOrEmpty(panels)) s += "  <color=#FFDB6B>" + panels + "</color>";
            return s;
        }

        string StoryNodeRecap(string id) => id switch
        {
            "prologue:2" => "The first Ice Aquifer is online and the colony has water.",
            "prologue:3" => "The Atmosphere Processor and the Deep-Core Mining Laser are online.",
            "prologue:4" => $"{MainGameData.BedsGoal} beds are ready for the shuttle crew.",
            "prologue:5" => "The second ice field is drilled and storm power is in place.",
            "prologue:6" => "The dust storm is survived and the landing contract is held.",
            "terraform:air" => "Air pressure has reached 0.30 atm.",
            "terraform:warmth" => "The planet has reached 0°C.",
            "terraform:water" => "Liquid water has reached 5%.",
            "terraform:plants" => MainGameRealisticPlanetData.Enabled ? "The first outdoor plants are growing on Mars." : "The planet is at 5°C and the first outdoor plants are growing.",
            "terraform:living" => "Mars is a living planet.",
            _ => TerraformGoalTitle(id) is string g ? g + " is reached." : "This section is complete.",
        };

        static string StoryNodeBeat(string id) => id switch
        {
            "prologue:2" => "A foothold on Mars: the first water flows. Every section from here leads toward a terraformed Mars.",
            "prologue:3" => "The colony breathes and mines its own materials.",
            "prologue:4" => "The colony can house its crew and grow.",
            "prologue:5" => "More water and power: the colony is ready for the storm.",
            "prologue:6" => "The outpost stands. Now the work of terraforming the whole planet begins.",
            "terraform:warming" => MainGameRealisticPlanetData.Enabled ? "Graphene disks made from Martian CO2 air helped warm Mars by about 30°C. Meltwater stands in ice-covered lakes." : "The planet is warming. The frozen poles can give up their CO2.",
            "terraform:polar" => MainGameRealisticPlanetData.Enabled ? "Polar CO2 is flowing into the air." : "Polar CO2 thickens the air. Local industry can carry the load.",
            "terraform:mining" => "Mars starts to supply itself instead of leaning on Earth.",
            "terraform:armstrong" => "Past the Armstrong limit, liquid water can stay on the surface.",
            "terraform:shield" => "A global magnetic shield protects the new atmosphere.",
            "terraform:thaw" => "Standing water returns to Mars.",
            "terraform:soil" => "The soil is clean enough for life.",
            "terraform:plants" => "The first outdoor plants take root.",
            "terraform:living" => MainGameRealisticPlanetData.Enabled ? "Breathable air, lakes and a green world: the storyline is complete." : "Breathable air, warm seas and forests: the storyline is complete.",
            _ => "One more step on the road to a terraformed Mars.",
        };

        string StoryNodeNext(string id)
        {
            if (id == "terraform:living") return "Mars is terraformed. Keep playing as long as you like.";
            string next;
            if (id != null && id.StartsWith("terraform:", StringComparison.Ordinal))
            {
                int i = MainGameWorksData.GoalIndex(id.Substring("terraform:".Length));
                next = i >= 0 && i + 1 < MainGameWorksData.Goals.Length ? GoalProgress(i + 1) : TerraformObjectiveText();
            }
            else if (id == "prologue:6" && TerraformChapterActive)
                next = TerraformObjectiveText();
            else if (MainGameStep >= MainGameData.MainGameSteps && TerraformChapterActive)
                next = TerraformObjectiveText();
            else if (MainGameStep >= MainGameData.MainGameSteps)
                return IsBuiltOrBuilding(MainGameBuildingId.WasteRecycler)
                    ? "Keep Playing to start terraforming Mars. Next build: a Science Lab."
                    : "Keep Playing to start terraforming Mars. First builds: a Waste Recycler and a Science Lab.";
            else
                next = ObjectiveText(out _, out _);
            if (string.IsNullOrEmpty(next)) next = "Follow the Objective Box.";
            if (next.StartsWith("DO THIS:", StringComparison.Ordinal)) next = next.Substring("DO THIS:".Length).Trim();
            return next;
        }

        static string StoryNodePanels(string id) => id switch
        {
            "prologue:2" => "New: the Details drawer on the HUD.",
            "prologue:4" => "New: the Power Panel (P).",
            "prologue:6" => "New: Planet Map Projects and the Plan (G) Remote Rig strip.",
            _ => "",
        };
    }
}

