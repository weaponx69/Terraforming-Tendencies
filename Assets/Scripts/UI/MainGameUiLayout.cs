namespace GameDevTV.RTS.UI
{
    /// <summary>Shared prologue HUD + hand strip metrics (keep in sync across MainGameHUD, briefing, hand).</summary>
    public static class MainGameUiLayout
    {
        public const float CardWidth = 168f;
        public const float CardHeight = 212f; // t559u declutter: was 244
        public const float CardSpacing = 10f;
        /// <summary>NLE-style timeline strip height at the absolute bottom of the HUD.</summary>
        public const float TimelineStripHeight = 112f; // + HOLD SPEED row (t271u); 2026-12-18 taller strip so the bigger timeline text has room (was 76)
        /// <summary>Gap between the top of the timeline strip and the card dock.</summary>
        public const float CardAboveTimelineGap = 8f;
        /// <summary>Card dock sits above the timeline strip (video-editor layout).</summary>
        public static float CardBottomMargin => TimelineStripHeight + CardAboveTimelineGap;
        public const float CardDockPadding = 8f;
        public const float HintGapAboveCards = 6f;

        // Objective line under the cards + bottom dock follows the auto-hide timeline (Brian 2026-12-21, t1484u:
        // "move the what to do next line under the cards and make the cards move down when the timeline auto hides").
        /// <summary>Compact DO THIS bar height, now docked directly under the hand cards.</summary>
        public const float ObjectiveUnderCardsHeight = 44f;
        public const float BottomDockGap = 6f;

        /// <summary>Live timeline height: thin line when auto-hidden, full strip when hovered.</summary>
        public static float LiveTimelineHeight => MainGameTimelineUI.CurrentVisualHeight;

        /// <summary>True while the DO THIS bar is on screen (it reserves room under the cards).</summary>
        public static bool ObjectiveStripShown
        {
            get
            {
                var hud = MainGameHUD.Instance;
                return hud == null || hud.ObjectiveStripShown;
            }
        }

        public static float ObjectiveStripBottomY => LiveTimelineHeight + BottomDockGap;

        /// <summary>Bottom of the card dock: above the live timeline, plus the DO THIS bar when it is shown.</summary>
        public static float LiveCardBottomMargin => ObjectiveStripShown
            ? ObjectiveStripBottomY + ObjectiveUnderCardsHeight + BottomDockGap
            : LiveTimelineHeight + MainGameTimelineUI.BuildBarOverhang + CardAboveTimelineGap;

        /// <summary>Top of the card dock (live).</summary>
        public static float LiveCardDockTopY => LiveCardBottomMargin + CardHeight + CardDockPadding;

        public static float CardDockTopY => CardBottomMargin + CardHeight + CardDockPadding;
        public static float AboveCardDockY => CardDockTopY + HintGapAboveCards;

        public const float BannerHeight = 92f; // t559u declutter: slim resource bar (objective moved to the hint pill)
        public const float StatsPanelWidth = 304f;
        public const float StatsPanelHeight = 340f;
        public const float StatsPanelCollapsedHeight = 40f;
        /// <summary>Width of the collapsed Details chip (t559u).</summary>
        public const float StatsChipWidth = 156f;
        /// <summary>Height of the single objective / hint pill above the card dock (t559u: was 76).</summary>
        public const float HintBarHeight = 100f; // v2 2026-12-16: room for up to four lines so the POWER instruction shows (was 56)

        /// <summary>Keep the stats stack above the yellow hint + card dock.</summary>
        public static float StatsPanelBottomInset => AboveCardDockY + HintBarHeight + 10f;
        public const float BannerRightReserveExtra = 12f;
    }
}