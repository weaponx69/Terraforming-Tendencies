using System.Collections.Generic;
using System.Text;

namespace GameDevTV.RTS.MainGame
{
    public enum MainGameBriefingTone
    {
        Progress,
        Concern,
        Crisis
    }

    public struct MainGameWeekMemory
    {
        public int Satisfaction;
        public int Faith;
        public int Oxygen;
        public int Step;
        public bool Storm;
    }

    /// <summary>
    /// What a person says after End Week: what the crew did, what they need next,
    /// and whether the news is bad enough to stop the clock.
    /// </summary>
    public readonly struct MainGameWeekBriefing
    {
        public readonly string Speaker;
        public readonly string Role;
        public readonly string Speech;
        public readonly MainGameBriefingTone Tone;

        public MainGameWeekBriefing(string speaker, string role, string speech, MainGameBriefingTone tone)
        {
            Speaker = speaker;
            Role = role;
            Speech = speech;
            Tone = tone;
        }

        /// <summary>Mara at landing, before the first week. Names the first job.</summary>
        public static MainGameWeekBriefing Opening(MainGameColony colony)
        {
            string speech = MainGameGuidance.OpeningSpeech(colony);
            string role = colony != null && colony.MainGameStep == 0 ? "FIRST: FIND ICE" : "Colony foreman";
            return new MainGameWeekBriefing("Mara Voss", role, speech, MainGameBriefingTone.Progress);
        }

        public static MainGameWeekBriefing Compose(
            MainGameColony colony,
            IReadOnlyList<string> log,
            MainGameWeekMemory before)
        {
            string next = colony.ContractCancelled
                ? "The contract is over."
                : colony.ObjectiveText(out _, out _);

            var did = new List<string>();
            var worry = new List<string>();
            bool crisis = colony.ContractCancelled;
            if (log != null)
            {
                for (int i = 0; i < log.Count; i++)
                {
                    string line = log[i];
                    if (string.IsNullOrEmpty(line)) continue;
                    if (line.Contains("cancelled the contract"))
                    {
                        crisis = true;
                        worry.Add(line);
                    }
                    else if (line.Contains("Colonists stopped"))
                        worry.Add("The crew stopped. Satisfaction is too low to keep terraforming.");
                    else if (line.Contains("AIR CRITICAL"))
                        worry.Add($"The air ran short. People breathed less than the {colony.O2Need()} the week required.");
                    // PK 25 (a): Regolith Processor lines before the Atmosphere Processor's "unpowered" check.
                    else if (line.Contains("from regolith processing"))
                        did.Add("The regolith crew processed soil. " + line);
                    else if (line.Contains("Regolith Processor"))
                        worry.Add(line);
                    // PK 25 (b): CO2 Collector lines, also before the "unpowered" check.
                    else if (line.Contains("CO2 collected from the air"))
                        did.Add("The CO2 crew ran the collectors. " + line);
                    else if (line.Contains("CO2 Collector"))
                        worry.Add(line);
                    // PK 26: Sabatier Plant and research lines, also before the "unpowered" check.
                    else if (line.Contains("from the Sabatier plant"))
                        did.Add("The fuel crew ran the Sabatier plant. " + line);
                    else if (line.Contains("Sabatier Plant"))
                        worry.Add(line);
                    else if (line.StartsWith("New card from research"))
                        did.Add(line);
                    else if (line.Contains("unpowered"))
                        worry.Add("The Atmosphere Processor had no power, so it made no air.");
                    else if (line.Contains("starved for ice"))
                        worry.Add("The Atmosphere Processor had no ice, so it made no air.");
                    else if (line.Contains("air. Colonists ran"))
                        did.Add(line.Replace(" Colonists ran the Atmosphere Processor.", " The crew ran the Atmosphere Processor."));
                    else if (line.StartsWith("Completed "))
                        did.Add("The crew finished the " + line.Substring("Completed ".Length) + ".");
                    else if (line.Contains("colonists landed"))
                        did.Add(line + ". They need beds and air.");
                    else if (line.Contains("from mine"))
                        did.Add("The mine crew brought in stock. " + line);
                    else if (line.Contains("Corporation holds the contract"))
                        did.Add(line);
                }
            }

            if (colony.DustStormActive && !before.Storm)
            {
                if (colony.AnyPoweredOxygen())
                {
                    did.Add("The dust storm reached camp and camp power went out, but the Windmill is keeping the Atmosphere Processor running");
                }
                else
                {
                    crisis = true;
                    worry.Add("The dust storm is on the camp. Camp power is dark. A Windmill within 2 tiles of the Atmosphere Processor has to run or the air stops.");
                }
            }
            if (!crisis && colony.Faith < before.Faith)
                worry.Add($"The corporation's faith fell to {colony.Faith}. " + MainGameGuidance.FaithRecoveryHint(colony));
            if (!crisis && colony.Satisfaction < before.Satisfaction)
                worry.Add($"Colonist satisfaction fell to {colony.Satisfaction}.");

            MainGameBriefingTone tone = crisis
                ? MainGameBriefingTone.Crisis
                : worry.Count > 0 ? MainGameBriefingTone.Concern : MainGameBriefingTone.Progress;

            string speaker;
            string role;
            if (tone == MainGameBriefingTone.Crisis)
            {
                speaker = "Auditor Kline";
                role = "Corporation";
            }
            else if (tone == MainGameBriefingTone.Concern)
            {
                speaker = "Ivo Pell";
                role = "Colonist";
            }
            else
            {
                speaker = "Mara Voss";
                role = "Colony foreman";
            }

            var speech = new StringBuilder();
            speech.Append("Week ").Append(colony.Week).Append(". ");
            if (tone == MainGameBriefingTone.Progress)
            {
                if (did.Count == 0)
                    speech.Append("The crew held the camp. Nothing new moved the air. ");
                else
                {
                    for (int i = 0; i < did.Count; i++)
                    {
                        speech.Append(did[i]);
                        if (!did[i].EndsWith(".")) speech.Append('.');
                        speech.Append(' ');
                    }
                }
                speech.Append("Next: ").Append(next);
            }
            else if (tone == MainGameBriefingTone.Concern)
            {
                for (int i = 0; i < worry.Count; i++)
                {
                    speech.Append(worry[i]);
                    if (!worry[i].EndsWith(".")) speech.Append('.');
                    speech.Append(' ');
                }
                speech.Append("What we need next: ").Append(next);
            }
            else
            {
                if (colony.ContractCancelled && !string.IsNullOrEmpty(colony.ContractMessage))
                    speech.Append(colony.ContractMessage).Append(" The mission is over.");
                else if (worry.Count > 0)
                    speech.Append(worry[0]).Append(' ');
                else
                    speech.Append("This week the mission slipped. ");
                if (!colony.ContractCancelled)
                    speech.Append("What we need next: ").Append(next);
            }

            // PK Phase 2 supply drops (Brian t638u): say a drop landed; Details lists the cargo and what is in stock.
            if (!colony.ContractCancelled && log != null)
                for (int i = 0; i < log.Count; i++)
                    if (log[i] != null && log[i].StartsWith("SUPPLY DROP from Earth"))
                    {
                        speech.Append(" A supply drop from Earth landed beside the Starship. Details shows the cargo and what is in stock.");
                        break;
                    }
            if (!colony.ContractCancelled)
                AppendColonyNews(speech, log);
            // Outposts and camps not in view (PK item 18): what they added to the planet this shift.
            if (!colony.ContractCancelled && !string.IsNullOrEmpty(colony.LastCampReport))
                speech.Append(' ').Append(colony.LastCampReport);
            return new MainGameWeekBriefing(speaker, role, speech.ToString().Trim(), tone);
        }

        /// <summary>
        /// Who did what this week (up to 2 crew lines) and up to 2 "Heads up" warnings for the coming week.
        /// </summary>
        static void AppendColonyNews(StringBuilder speech, IReadOnlyList<string> log)
        {
            if (log == null) return;
            var crew = new List<string>();
            var heads = new List<string>();
            for (int i = 0; i < log.Count; i++)
            {
                string line = log[i];
                if (string.IsNullOrEmpty(line)) continue;
                if (line.StartsWith("Heads up: "))
                {
                    if (heads.Count < 2) heads.Add(line.Substring("Heads up: ".Length));
                }
                else if (crew.Count < 2 && (line.Contains(" started the ") || line.Contains(" joined the ")
                         || line.Contains("resting this week") || line.Contains(" is sick")
                         || line.Contains("exhausted —") || line.Contains("went hungry")
                         || line.Contains("went thirsty") || line.Contains("skipped their day off")))
                {
                    crew.Add(line);
                }
            }
            if (crew.Count > 0)
            {
                speech.Append("\nCrew: ");
                for (int i = 0; i < crew.Count; i++)
                {
                    if (i > 0) speech.Append(' ');
                    speech.Append(crew[i]);
                }
            }
            if (heads.Count > 0)
            {
                speech.Append("\nHeads up: ");
                for (int i = 0; i < heads.Count; i++)
                {
                    if (i > 0) speech.Append(' ');
                    speech.Append(heads[i]);
                }
            }
        }
    }
}
