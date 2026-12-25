using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.UI;
using UnityEngine;

namespace GameDevTV.RTS.Player
{
    /// <summary>
    /// A planetary project as a hand card (PK item 18 gaps pass, t682u). Like the Research card, it is seated in the
    /// MainGame hand when it is useful: up to three projects that can start now (or only lack Materials), ordered for the
    /// next goal. Playing it starts the same project as the Planet Map's Projects box, which stays as the overview.
    /// Cards are made at runtime (no asset); one instance per project.
    /// </summary>
    public class PlanetProjectCardSO : BlueprintCardSO
    {
        public MainGamePlanetProject project;

        static readonly Dictionary<MainGamePlanetProject, PlanetProjectCardSO> cards = new();

        public static PlanetProjectCardSO For(MainGamePlanetProject p, Sprite icon)
        {
            if (!cards.TryGetValue(p, out var card) || card == null)
            {
                card = CreateInstance<PlanetProjectCardSO>();
                card.project = p;
                card.name = "PlanetProject_" + p;
                card.hideFlags = HideFlags.DontSave;
                cards[p] = card;
            }
            var d = MainGameWorksData.Def(p);
            card.cardName = d.Name;
            card.cardDescription = $"{d.Cost} Materials, {MainGameWorksData.FormatYears(d.DurationYears)}. {d.Effect}.";
            if (card.icon == null) card.icon = icon;
            return card;
        }

        public int Shifts => MainGameWorksData.Def(project).Shifts;

        public override string GetCardGoal() => "TERRAFORM";

        public override int GetMaterialsPlayCost() => MainGameWorksData.Def(project).Cost;

        public string WhyNot()
        {
            var c = MainGameController.Instance?.Colony;
            return c == null ? "The colony isn't ready." : c.WhyCannotStartProject(project);
        }

        public override bool CanApply() => MainGameController.IsActive && WhyNot().Length == 0;

        public override void Apply()
        {
            var c = MainGameController.Instance?.Colony;
            if (c == null) return;
            bool ok = c.TryStartProject(project);
            MainGameHUD.Instance?.ShowNote(new List<string> { c.LastPlanetNote });
            if (ok) MainGameTimeLapse.RecordPlay();
        }
    }

    /// <summary>
    /// Outbreak Protocol (Brian 2026-12-20, approved): a clickable hand card seated while any founded, inhabited camp has
    /// sick crew (or a sickness alert). Playing it starts continuous real-time treatment at every sick camp, active or remote.
    /// Runtime card (no asset), one shared instance.
    /// </summary>
    public class OutbreakProtocolCardSO : BlueprintCardSO
    {
        static OutbreakProtocolCardSO card;

        public static OutbreakProtocolCardSO Get(Sprite icon)
        {
            if (card == null)
            {
                card = CreateInstance<OutbreakProtocolCardSO>();
                card.name = "OutbreakProtocolCard";
                card.hideFlags = HideFlags.DontSave;
                card.cardName = "Outbreak Protocol";
            }
            if (card.icon == null) card.icon = icon;
            var c = MainGameController.Instance?.Colony;
            card.cardDescription = c != null ? c.OutbreakProtocolTooltip()
                : "Treat sick colonists: they recover over 24 colony hours of continuous real time instead of a week.";
            return card;
        }

        public override string GetCardGoal() => "MEDICAL";
        public override int GetMaterialsPlayCost() => 0;

        public string WhyNot()
        {
            var c = MainGameController.Instance?.Colony;
            return c == null ? "The colony isn't ready." : c.WhyCannotStartOutbreakProtocol();
        }

        public override bool CanApply() => MainGameController.IsActive && WhyNot().Length == 0;

        public override void Apply()
        {
            var c = MainGameController.Instance?.Colony;
            if (c == null) return;
            bool ok = c.TryStartOutbreakProtocol(-1, out string msg);
            MainGameHUD.Instance?.PrependNote(msg);
            if (ok) MainGameTimeLapse.RecordPlay();
        }
    }
}

