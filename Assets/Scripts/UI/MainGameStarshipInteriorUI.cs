using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.Player;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>What sits in one compartment of the Starship cutaway (PK item 30).</summary>
    public enum StarshipBayKind
    {
        PackedCargo = 0,
        Bridge,
        CrewDeck,
        RestBay,
        Lounge,
        EngineSkirt,
        HydroponicsKit,
        HydroponicsRack,
        // PK item 30 (d), Brian t84u (appended last): a cargo bay that can be fitted with bunks, and the fitted quarters.
        CrewQuartersKit,
        CrewQuarters,
        // HGW-431: Cargo Bay L-3 3D-Printing Workshop.
        WorkshopKit,
        Workshop
    }

    /// <summary>One compartment of the Starship cutaway: deck 0 = upper, bay 0 = forward (nose side).</summary>
    public readonly struct StarshipBay
    {
        public readonly int Deck;
        public readonly int Bay;
        public readonly StarshipBayKind Kind;
        public readonly string Name;
        public readonly string Sub;
        public readonly string Description;

        public StarshipBay(int deck, int bay, StarshipBayKind kind, string name, string sub, string description)
        {
            Deck = deck; Bay = bay; Kind = kind; Name = name; Sub = sub; Description = description;
        }

        /// <summary>Landing rooms that can never be cleared, converted or demolished.</summary>
        public bool Locked => Kind == StarshipBayKind.Bridge || Kind == StarshipBayKind.CrewDeck
            || Kind == StarshipBayKind.RestBay || Kind == StarshipBayKind.Lounge;
        public bool Packed => Kind == StarshipBayKind.PackedCargo;
        public bool HydroKit => Kind == StarshipBayKind.HydroponicsKit;
        public bool HydroRack => Kind == StarshipBayKind.HydroponicsRack;
        public bool QuartersKit => Kind == StarshipBayKind.CrewQuartersKit;
        public bool Quarters => Kind == StarshipBayKind.CrewQuarters;
        public bool IsWorkshopKit => Kind == StarshipBayKind.WorkshopKit;
        public bool IsWorkshop => Kind == StarshipBayKind.Workshop;
    }

    /// <summary>
    /// PK item 30 step (a), APPROVED 2026-12-05 (Brian t75u): the fixed landing layout of the Starship Command Post's
    /// interior. 3 decks x 5 bays (a 9 m hull fits three ~2.6 m decks; ~32 m of usable barrel makes five ~6.5 m bays).
    /// View only: no costs, no clearing, no yields, nothing saved. The engine skirt sits aft of the grid and is unusable.
    /// </summary>
    public static class StarshipInteriorLayout
    {
        public const int Decks = 3;
        public const int BaysPerDeck = 5;
        public const int BayCount = Decks * BaysPerDeck;

        public static readonly string[] DeckNames = { "Upper deck", "Mid deck", "Lower deck" };
        public static readonly string[] DeckShort = { "UPPER", "MID", "LOWER" };
        static readonly string[] DeckLetters = { "U", "M", "L" };

        const string CargoDescription =
            "Leftover crates from the colony kit the cargo hold brought down: rations, spare parts and the first " +
            "equipment. A ship built for 100 people carried only 12, so the rest of the space went to supplies. Packed full for now.";

        public static readonly StarshipBay EngineSkirt = new(-1, -1, StarshipBayKind.EngineSkirt,
            "Engine Skirt", "Unusable",
            "Six Raptor engines and their propellant plumbing. Too hot, too cramped and too full of lines to fit out. " +
            "Nothing can go here.");

        static StarshipBay[] cached;

        /// <summary>All 15 grid compartments, deck by deck, forward to aft.</summary>
        public static IReadOnlyList<StarshipBay> Bays => cached ??= Build();

        public static StarshipBay At(int deck, int bay) => Bays[deck * BaysPerDeck + bay];

        /// <summary>Landing layout plus the first Hydroponics kit/rack overlay (PK item 32 (a)).</summary>
        public static StarshipBay Effective(int index, MainGameColony colony = null)
        {
            if (index == 99) return EngineSkirt;
            int rack = MainGameColony.HydroRackForBay(index);
            if (rack >= 0)
                return MainGameColony.DescribeHydroBay(colony, rack);
            int quarters = MainGameColony.CrewQuartersForBay(index);
            if (quarters >= 0)
                return MainGameColony.DescribeQuartersBay(colony, quarters);
            if (index == MainGameColony.WorkshopBayIndex)
                return MainGameColony.DescribeWorkshopBay(colony);
            return Bays[index];
        }

        public static int Count(StarshipBayKind kind)
        {
            int n = 0;
            foreach (var b in Bays) if (b.Kind == kind) n++;
            return n;
        }

        public static int CountEffective(StarshipBayKind kind, MainGameColony colony = null)
        {
            int n = 0;
            for (int i = 0; i < BayCount; i++)
                if (Effective(i, colony).Kind == kind) n++;
            return n;
        }

        static StarshipBay[] Build()
        {
            var list = new StarshipBay[BayCount];
            for (int d = 0; d < Decks; d++)
                for (int b = 0; b < BaysPerDeck; b++)
                    list[d * BaysPerDeck + b] = Cargo(d, b);

            int seats = MainGameData.CommandPostRestSeats;
            int crew = MainGameData.StartColonists;
            int half = crew / 2;

            list[0] = new StarshipBay(0, 0, StarshipBayKind.Bridge, "Bridge", "Flight deck",
                "The flight deck that flew the crew from Earth orbit to Mars. Its consoles now run the camp's comms and " +
                "the corporate uplink. Locked: it stays as it is.");
            list[1] = new StarshipBay(0, 1, StarshipBayKind.Lounge, "Lounge", $"{seats} day-off seats",
                $"The crew lounge, with the {seats} day-off seats every colonist shares from landing day. The Urban " +
                "Green Commons adds more seats outside. Locked: it stays as it is.");
            string crewDesc =
                $"Stacked bunks for all {crew} landing crew, one for each colonist who flew in. They count as beds exactly like " +
                "Habitat beds. More bunks can be fitted in unloaded cargo bays. Locked: it stays as it is.";
            list[5] = new StarshipBay(1, 0, StarshipBayKind.CrewDeck, "Crew Deck", $"Bunks 1–{half}", crewDesc);
            list[6] = new StarshipBay(1, 1, StarshipBayKind.CrewDeck, "Crew Deck", $"Bunks {half + 1}–{crew}", crewDesc);
            list[7] = new StarshipBay(1, 2, StarshipBayKind.RestBay, "Rest Bay", "Recovery bay",
                "Where worn-out colonists recover for 7 days, in any free ship bunk or Habitat bed. Locked: it stays as it is.");
            return list;
        }

        static StarshipBay Cargo(int deck, int bay) => new(deck, bay, StarshipBayKind.PackedCargo,
            $"Cargo Bay {DeckLetters[deck]}-{bay + 1}", "Colony-kit crates", CargoDescription);
    }

    /// <summary>
    /// PK item 30 step (a): side-on cutaway of the Starship Command Post (Enter Ship on the Command Post context menu).
    /// A navy panel between the top banner and the yellow hint bar, so the banner, hint bar and card dock stay visible.
    /// Opening from the Command Post menu ends ride-along and cancels any building ghost. Opening from Tab
    /// ride-along (<see cref="OpenForSpectate"/>) keeps spectate and highlights a bay. Building cards that need a
    /// map click are refused while it is open. Esc closes it first (handled in <see cref="PauseMenuUI"/> through
    /// <see cref="ConsumeEscape"/>), then the pause menu / leave-ride-along behave as usual. PK 32 (a): the reserved
    /// Hydroponics kit bay can be fitted from this view.
    /// </summary>
    public sealed class MainGameStarshipInteriorUI : MonoBehaviour
    {
        public static MainGameStarshipInteriorUI Instance { get; private set; }
        public static bool IsOpen { get; private set; }
        /// <summary>True when the cutaway was opened by Tab ride-along (do not Exit spectate on show).</summary>
        public static bool OpenedFromSpectate { get; private set; }

        public const string RefuseCardNote = "Close the Starship view (Esc) to place buildings outside.";

        // HGW palette (MainMenuArt).
        static readonly Color Navy = new Color32(0x0B, 0x1E, 0x3F, 255);
        static readonly Color CardNavy = new Color32(0x12, 0x2A, 0x57, 255);
        static readonly Color DeepNavy = new Color32(0x06, 0x10, 0x26, 255);
        static readonly Color Orange = new Color32(0xFF, 0x6B, 0x1A, 255);
        static readonly Color Yellow = new Color32(0xFF, 0xD2, 0x3F, 255);
        static readonly Color Cyan = new Color32(0x00, 0xC2, 0xFF, 255);
        static readonly Color Sky = new Color32(0x6F, 0xB8, 0xFF, 255);
        static readonly Color Red = new Color32(0xE6, 0x39, 0x46, 255);
        static readonly Color White = new Color32(0xF5, 0xF5, 0xF5, 255);
        static readonly Color Steel = new Color32(0xB9, 0xC2, 0xCC, 255);

        // Panel sits between the banner and the hint bar (1920x1080 reference).
        const float PanelMarginX = 16f;
        const float PanelGap = 8f;

        // Hull art (pixels = texture pixels, 1:1 at reference resolution).
        const int HullW = 1180, HullH = 400;
        const float HullCy = 200f, HullR = 150f, Shell = 10f, Shield = 14f;
        const float NoseX0 = 8f, NoseX1 = 196f, SkirtX0 = 1016f, SkirtX1 = 1172f;
        const float GridX0 = 208f, GridX1 = 1004f;

        GameObject canvasGo;
        RectTransform panel;
        TextMeshProUGUI infoTitle, infoSub, infoBody, infoStatus;
        Image infoAccent;
        readonly List<Image> tileFrames = new();
        readonly List<TextMeshProUGUI> tileNames = new();
        readonly List<TextMeshProUGUI> tileSubs = new();
        readonly List<TextMeshProUGUI> tileTags = new();
        readonly List<RawImage> tileIcons = new();
        Image skirtFrame;
        int hovered = -2;
        int lastHydroSig = int.MinValue;
        int pinned = -1; // last hovered or clicked Hydroponics bay; keeps its info (and Upgrade button) up while the mouse moves to the button
        Button upgradeBtn;
        TextMeshProUGUI subtitle;
        TextMeshProUGUI upgradeLabel;
        RectTransform infoBodyRt;
        TMP_FontAsset font;

        static readonly Dictionary<StarshipBayKind, Texture2D> Icons = new();
        static Texture2D hullTex;

        public static void Open()
        {
            if (MainGamePrologueGlobe.GlobeOpen) MainGamePlanetMapUI.Instance.Close();
            // PK 42D v4 (Brian t550u / t555u): Enter Ship opens the 3D cutaway; the flat map is only a fallback when
            // there is no 3D Starship (old Command Post model).
            if (MainGameController.Instance != null && MainGameOutpostHub.IsOutpost) return; // outpost camps have no Starship
            if (MainGameShipView3D.TryOpen()) { if (IsOpen && Instance != null) Instance.Hide(); return; }
            if (!MainGameController.IsActive) return;
            EnsureInstance();
            Instance.Show(endSpectate: true, highlightBay: -1);
        }

        /// <summary>
        /// Open (or refocus) the cutaway while riding along. Does not end spectate. Highlights
        /// <paramref name="bayIndex"/> when in range (yellow frame + info panel).
        /// </summary>
        public static void OpenForSpectate(int bayIndex)
        {
            if (!MainGameController.IsActive) return;
            if (MainGameOutpostHub.IsOutpost) return; // Fix #3: outpost camps have no Starship
            EnsureInstance();
            Instance.Show(endSpectate: false, highlightBay: bayIndex);
        }

        static void EnsureInstance()
        {
            if (Instance != null) return;
            var go = new GameObject(nameof(MainGameStarshipInteriorUI));
            go.AddComponent<MainGameStarshipInteriorUI>();
        }

        public static void Close()
        {
            MainGameShipView3D.Close();
            if (Instance != null) Instance.Hide();
            IsOpen = false;
            OpenedFromSpectate = false;
        }

        /// <summary>Esc while the cutaway is up (pause menu closed): close it instead of opening the menu.</summary>
        public static bool ConsumeEscape()
        {
            if (MainGameShipView3D.ConsumeEscape()) return true;
            if (IsOpen && OpenedFromSpectate && GameDevTV.RTS.MainGame.MainGameSpectate.IsActive) return false; // HGW-183: one Esc leaves ride-along, which closes this too
            if (!IsOpen || PauseMenuUI.IsOpen) return false;
            Close();
            return true;
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            IsOpen = false;
            if (canvasGo != null) Destroy(canvasGo);
        }

        void Show(bool endSpectate, int highlightBay)
        {
            OpenedFromSpectate = !endSpectate;
            // Manual Enter Ship ends ride-along; Tab→cutaway keeps it. Ghost always cancelled.
            if (endSpectate && MainGameSpectate.IsActive) MainGameSpectate.Exit(restoreCamera: true);
            PlayerInput.CancelActivePlacement();
            if (canvasGo == null) BuildUi();
            canvasGo.SetActive(true);
            IsOpen = true;
            RefreshTiles();
            if (highlightBay >= 0 && highlightBay < StarshipInteriorLayout.BayCount)
            {
                pinned = highlightBay;
                SetInfo(highlightBay);
            }
            else
                SetInfo(hovered < 0 ? -1 : hovered);
        }

        void Hide()
        {
            if (canvasGo != null) canvasGo.SetActive(false);
            IsOpen = false;
            OpenedFromSpectate = false;
            pinned = -1;
        }

        void Update()
        {
            if (!IsOpen) return;
            if (!MainGameController.IsActive || MainMenuUI.IsOpen) { Close(); return; }
            if (MainGameController.Instance != null && MainGameOutpostHub.IsOutpost) { Close(); return; } // Fix #3
            var scan = MainGameDroneScan.Instance;
            if (scan != null && (scan.AwaitingMarkPick || scan.ScanMode)) Close();
            var colony = MainGameController.Instance?.Colony;
            if (colony != null && colony.HydroSignature() != lastHydroSig)
                RefreshTiles();
        }

        // ── Info box ─────────────────────────────────────────────────────────

        internal void OnHover(int index, bool enter)
        {
            if (enter)
            {
                pinned = MainGameColony.HydroRackForBay(index) >= 0 ? index : -1;
                SetInfo(index);
            }
            else if (hovered == index) SetInfo(-1);
        }

        void SetInfo(int index)
        {
            hovered = index;
            if (index < 0 && pinned >= 0) index = pinned;
            var colonyNow = MainGameController.Instance?.Colony;
            for (int i = 0; i < tileFrames.Count; i++)
                if (tileFrames[i] != null) tileFrames[i].color = i == index ? Yellow : FrameColor(StarshipInteriorLayout.Effective(i, colonyNow));
            if (skirtFrame != null) skirtFrame.color = index == 99 ? Yellow : new Color(Red.r, Red.g, Red.b, 0.55f);
            if (infoTitle == null) return;
            SetUpgradeButton(index, colonyNow);

            if (index < 0)
            {
                infoAccent.color = Cyan;
                infoTitle.text = "STARSHIP INTERIOR";
                infoSub.text = $"{StarshipInteriorLayout.Decks} decks × {StarshipInteriorLayout.BaysPerDeck} bays · {colonyNow?.ShipBunks() ?? MainGameData.ShipStartBunks} bunks aboard";
                infoBody.text =
                    $"The ship that landed the colony. It has {colonyNow?.ShipBunks() ?? MainGameData.ShipStartBunks} bunks, one for each of the {MainGameData.StartColonists} who flew in " +
                    "plus any quarters you fit. They count as beds like Habitat beds. The cargo hold brought down the colony kit." +
                    "\n\nHover a bay to see what's inside. Click a Hydroponics " +
                    $"kit to fit a rack ({MainGameData.HydroRackMineralCost} and {MainGameData.HydroRack2MineralCost} Materials, {MainGameData.BuildTimeText(MainGameColony.HydroFitCrewHours(0), 1)} each), " +
                    $"or a marked cargo bay to fit {MainGameData.CrewQuartersBunksPerBay} bunks ({MainGameData.CrewQuartersMineralCost} Materials, {MainGameData.BuildTimeText(MainGameColony.CrewQuartersCrewHours, 1)}). " +
                    "Click a fitted rack to upgrade it to Mk II or Mk III.";
                infoStatus.text = "<color=#00C2FF><b>LOCKED</b></color> room  ·  <color=#FF6B1A><b>PACKED</b></color> cargo  ·  <color=#3DC463><b>KIT</b></color> ready to fit  ·  <color=#6FB8FF><b>BUNKS</b></color> fit quarters  ·  <color=#E63946><b>UNUSABLE</b></color>";
                return;
            }

            var colony = MainGameController.Instance?.Colony;
            var bay = StarshipInteriorLayout.Effective(index, colony);
            infoAccent.color = KindColor(bay.Kind);
            infoTitle.text = bay.Name.ToUpperInvariant();
            infoSub.text = bay.Deck >= 0
                ? $"{StarshipInteriorLayout.DeckNames[bay.Deck]} · bay {bay.Bay + 1} · {bay.Sub}"
                : "Aft section · " + bay.Sub;
            infoBody.text = bay.Description;
            infoStatus.text = StatusLine(bay, colony);
        }

        public static string StatusLine(StarshipBay bay, MainGameColony colony)
        {
            if (bay.Locked)
                return "<color=#00C2FF><b>LOCKED</b></color>  Landing room, stays as it is";
            if (bay.Kind == StarshipBayKind.EngineSkirt)
                return "<color=#E63946><b>UNUSABLE</b></color>  Engines and plumbing";
            if (bay.Packed)
                return "<color=#FF6B1A><b>PACKED</b></color>  Full of colony-kit crates";
            int rack = MainGameColony.HydroRackForBay(bay.Deck * StarshipInteriorLayout.BaysPerDeck + bay.Bay);
            int quarters = MainGameColony.CrewQuartersForBay(bay.Deck * StarshipInteriorLayout.BaysPerDeck + bay.Bay);
            if (bay.Quarters)
                return $"<color=#6FB8FF><b>QUARTERS</b></color>  +{MainGameData.CrewQuartersBunksPerBay} bunks · ship sleeps {(colony != null ? colony.ShipBunks() : MainGameData.ShipStartBunks)}";
            if (bay.QuartersKit && colony != null && colony.CrewQuartersStateOf(quarters) == MainGameHydroRackState.Building)
                return $"<color=#FFD23F><b>FITTING</b></color>  {colony.CrewQuartersWeeksDoneOf(quarters)} of {System.Math.Max(1, colony.CrewQuartersWeeksTotalOf(quarters))} crew-hours" + ShipFitWaitSuffix(colony);
            if (bay.QuartersKit)
                return $"<color=#6FB8FF><b>CAN FIT BUNKS</b></color>  Click to start: {MainGameData.CrewQuartersMineralCost} Materials, {MainGameData.WorkdaysText(MainGameColony.CrewQuartersCrewHours, 1)}, +{MainGameData.CrewQuartersBunksPerBay} bunks";
            if (bay.Kind == StarshipBayKind.HydroponicsKit && colony != null && colony.HydroRackStateOf(rack) == MainGameHydroRackState.Building)
                return $"<color=#FFD23F><b>FITTING</b></color>  {colony.HydroRackWeeksDoneOf(rack)} of {System.Math.Max(1, colony.HydroRackWeeksTotalOf(rack))} crew-hours" + ShipFitWaitSuffix(colony);
            if (bay.Kind == StarshipBayKind.HydroponicsKit)
                return $"<color=#3DC463><b>READY TO FIT</b></color>  Click to start — {MainGameColony.HydroFitCost(rack)} Materials, {MainGameData.BuildTimeText(MainGameColony.HydroFitCrewHours(rack), 1)}";
            if (bay.Kind == StarshipBayKind.HydroponicsRack)
            {
                int level = colony != null ? colony.HydroRackLevelOf(rack) : 1;
                string lvl = MainGameColony.HydroLevelName(level);
                if (colony != null && !colony.IsHydroponicsPowered())
                    return $"<color=#E63946><b>UNPOWERED</b></color>  {lvl} · the rack uses the Command Post's power";
                var op = colony?.HydroOperatorFor(rack);
                // Item 32 (a3): the rack grew nothing last shift for want of water.
                if (colony != null && colony.HydroRackNoWaterOf(rack))
                    return $"<color=#E63946><b>NO WATER</b></color>  {lvl} · needs {MainGameColony.PerDay(MainGameColony.HydroWaterFor(level))} water a day (tanks + spare ice: {colony.HydroWaterAvailable()})";
                if (colony != null && colony.HydroRackUpgradingOf(rack))
                    return $"<color=#FFD23F><b>UPGRADING</b></color>  {colony.HydroRackWeeksDoneOf(rack)} of {System.Math.Max(1, colony.HydroRackWeeksTotalOf(rack))} crew-hours" + ShipFitWaitSuffix(colony)
                        + (op != null ? $" · still {MainGameColony.PerDay(MainGameColony.HydroYieldFor(op, level))} meals a day" : "");
                if (op != null)
                    return $"<color=#3DC463><b>ONLINE</b></color>  {lvl} · {MainGameColony.PerDay(MainGameColony.HydroYieldFor(op, level))} meals a day with {op.FirstName} · {MainGameColony.HydroWaterFor(level)} water";
                return $"<color=#FFD23F><b>IDLE</b></color>  {lvl} · needs a Grower or Generalist on shift";
            }
            return "";
        }

        static readonly Color GrowGreen = new Color32(0x3D, 0xC4, 0x63, 255);

        static Color KindColor(StarshipBayKind k) => k switch
        {
            StarshipBayKind.Bridge => Cyan,
            StarshipBayKind.CrewDeck => Cyan,
            StarshipBayKind.RestBay => Cyan,
            StarshipBayKind.Lounge => Cyan,
            StarshipBayKind.PackedCargo => Orange,
            StarshipBayKind.HydroponicsKit => GrowGreen,
            StarshipBayKind.HydroponicsRack => GrowGreen,
            StarshipBayKind.CrewQuartersKit => Sky,
            StarshipBayKind.CrewQuarters => Sky,
            _ => Red
        };

        static Color FrameColor(StarshipBay b)
        {
            if (b.Locked) return new Color(Cyan.r, Cyan.g, Cyan.b, 0.75f);
            if (b.HydroKit || b.HydroRack) return new Color(GrowGreen.r, GrowGreen.g, GrowGreen.b, 0.85f);
            if (b.QuartersKit || b.Quarters) return new Color(Sky.r, Sky.g, Sky.b, 0.9f);
            return new Color(Orange.r, Orange.g, Orange.b, 0.6f);
        }

        // ── Build ────────────────────────────────────────────────────────────

        void BuildUi()
        {
            font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");

            canvasGo = new GameObject("StarshipInterior_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1100; // over the HUD (500), under the context menu (1200) and research picker
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            float bottom = MainGameUiLayout.AboveCardDockY + 76f + PanelGap; // above the yellow hint bar
            float top = MainGameUiLayout.BannerHeight + PanelGap;            // under the top banner
            float right = MainGameUiLayout.StatsPanelWidth + 24f;            // leave the right stats panel visible

            // "Menu" in the name makes UiPlaythroughUtil.PointerBlocksWorldInteraction treat it as UI.
            panel = NewRect("StarshipInteriorMenu", canvasGo.transform);
            panel.anchorMin = Vector2.zero; panel.anchorMax = Vector2.one;
            panel.offsetMin = new Vector2(PanelMarginX, bottom);
            panel.offsetMax = new Vector2(-right, -top);
            var bg = panel.gameObject.AddComponent<Image>();
            bg.color = new Color(Navy.r, Navy.g, Navy.b, 0.97f);
            bg.raycastTarget = true;
            var outline = panel.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.8f);
            outline.effectDistance = new Vector2(2f, -2f);

            // Orange slanted accent bar + header.
            var accent = NewImage("HeaderAccent", panel, Orange);
            Anchor(accent.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -50), new Vector2(26, -14));
            var title = NewText("Title", panel, "STARSHIP COMMAND POST  ·  CUTAWAY", 28f, FontStyles.Bold | FontStyles.Italic, White);
            Anchor(title.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(36, -54), new Vector2(-260, -10));
            var sub = NewText("Subtitle", panel,
                $"50 m × 9 m, lying on its side  ·  {MainGameData.ShipStartBunks} bunks aboard  ·  cargo hold brought the colony kit",
                15f, FontStyles.Normal, new Color(0.75f, 0.84f, 0.95f, 1f));
            Anchor(sub.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(38, -78), new Vector2(-260, -52));
            subtitle = sub;

            // Close button.
            var closeGo = new GameObject("BackToMapButton", typeof(RectTransform), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(panel, false);
            var crt = (RectTransform)closeGo.transform;
            Anchor(crt, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-236, -56), new Vector2(-16, -14));
            var cimg = closeGo.GetComponent<Image>();
            cimg.color = Orange;
            var cbtn = closeGo.GetComponent<Button>();
            var cc = cbtn.colors; cc.highlightedColor = new Color(1f, 0.85f, 0.6f); cc.pressedColor = new Color(0.8f, 0.4f, 0.1f); cbtn.colors = cc;
            cbtn.onClick.AddListener(Close);
            var clabel = NewText("Label", crt, "BACK TO MAP  (Esc)", 17f, FontStyles.Bold, DeepNavy);
            clabel.alignment = TextAlignmentOptions.Center;
            Stretch(clabel.rectTransform);

            // Hull art area (left), info box (right).
            var art = NewRect("HullArea", panel);
            Anchor(art, new Vector2(0, 0), new Vector2(0, 0), new Vector2(14, 44), new Vector2(14 + HullW, 44 + HullH));
            BuildHull(art);

            var info = NewImage("InfoBox", panel, new Color(DeepNavy.r, DeepNavy.g, DeepNavy.b, 0.95f));
            Anchor(info.rectTransform, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-(1576f - 14f - HullW - 30f) + 0f, 44), new Vector2(-16, -94));
            info.raycastTarget = false;
            var infoOl = info.gameObject.AddComponent<Outline>();
            infoOl.effectColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.35f);
            infoAccent = NewImage("InfoAccent", info.rectTransform, Cyan);
            Anchor(infoAccent.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -6), new Vector2(0, 0));
            infoTitle = NewText("InfoTitle", info.rectTransform, "", 22f, FontStyles.Bold, White);
            Anchor(infoTitle.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -44), new Vector2(-10, -12));
            infoSub = NewText("InfoSub", info.rectTransform, "", 14f, FontStyles.Italic, new Color(0.75f, 0.84f, 0.95f, 1f));
            Anchor(infoSub.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -86), new Vector2(-10, -44));
            infoSub.textWrappingMode = TextWrappingModes.Normal;
            infoBody = NewText("InfoBody", info.rectTransform, "", 15f, FontStyles.Normal, White);
            Anchor(infoBody.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(14, 54), new Vector2(-12, -92));
            infoBodyRt = infoBody.rectTransform;
            infoBody.alignment = TextAlignmentOptions.TopLeft;
            infoBody.textWrappingMode = TextWrappingModes.Normal;
            infoStatus = NewText("InfoStatus", info.rectTransform, "", 13f, FontStyles.Normal, White);
            Anchor(infoStatus.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(14, 10), new Vector2(-10, 50));
            infoStatus.textWrappingMode = TextWrappingModes.Normal;
            infoStatus.alignment = TextAlignmentOptions.BottomLeft;

            // Upgrade button (online Hydroponics Rack only), sits between the description and the status line.
            var upGo = new GameObject("UpgradeRackButton", typeof(RectTransform), typeof(Image), typeof(Button));
            upGo.transform.SetParent(info.rectTransform, false);
            var urt = (RectTransform)upGo.transform;
            Anchor(urt, new Vector2(0, 0), new Vector2(1, 0), new Vector2(14, 52), new Vector2(-12, 114));
            upGo.GetComponent<Image>().color = GrowGreen;
            upgradeBtn = upGo.GetComponent<Button>();
            var uc = upgradeBtn.colors; uc.highlightedColor = new Color(0.75f, 1f, 0.8f); uc.pressedColor = new Color(0.2f, 0.6f, 0.3f); upgradeBtn.colors = uc;
            upgradeBtn.onClick.AddListener(OnUpgradeClicked);
            upgradeLabel = NewText("Label", urt, "UPGRADE", 17f, FontStyles.Bold, DeepNavy);
            upgradeLabel.alignment = TextAlignmentOptions.Center;
            upgradeLabel.textWrappingMode = TextWrappingModes.Normal;
            Stretch(upgradeLabel.rectTransform);
            upGo.SetActive(false);

            var foot = NewText("Footer", panel,
                "View only for now: locked rooms stay as they are, and packed bays still hold the colony kit. Building cards wait until you return to the map.",
                13f, FontStyles.Italic, new Color(0.62f, 0.7f, 0.8f, 1f));
            Anchor(foot.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(24, 10), new Vector2(-24, 38));
        }

        void BuildHull(RectTransform art)
        {
            var raw = new GameObject("HullCutaway", typeof(RectTransform), typeof(RawImage));
            raw.transform.SetParent(art, false);
            Stretch((RectTransform)raw.transform);
            var ri = raw.GetComponent<RawImage>();
            ri.texture = HullTexture();
            ri.raycastTarget = false;

            float inner = HullR - Shell - 2f;
            float gy0 = HullCy - (HullR - Shield - 2f), gy1 = HullCy + inner;
            float deckH = (gy1 - gy0) / StarshipInteriorLayout.Decks;
            float bayW = (GridX1 - GridX0) / StarshipInteriorLayout.BaysPerDeck;

            // Deck floors (stainless plates) and bulkheads.
            for (int d = 1; d < StarshipInteriorLayout.Decks; d++)
            {
                var floor = NewImage("DeckFloor" + d, art, Steel);
                floor.raycastTarget = false;
                float y = gy1 - d * deckH;
                Anchor(floor.rectTransform, Vector2.zero, Vector2.zero, new Vector2(GridX0 - 6, y - 2), new Vector2(SkirtX0 + 2, y + 2));
            }

            // Deck name tags in the nose.
            for (int d = 0; d < StarshipInteriorLayout.Decks; d++)
            {
                float y0 = gy1 - (d + 1) * deckH;
                var tag = NewText("DeckTag" + d, art, StarshipInteriorLayout.DeckShort[d], 12f, FontStyles.Bold,
                    new Color(0.7f, 0.82f, 0.95f, 0.9f));
                tag.alignment = TextAlignmentOptions.MidlineRight;
                Anchor(tag.rectTransform, Vector2.zero, Vector2.zero, new Vector2(NoseX0 + 104, y0), new Vector2(NoseX1 - 8, y0 + deckH));
                tag.overflowMode = TextOverflowModes.Overflow;
            }

            tileFrames.Clear();
            tileNames.Clear(); tileSubs.Clear(); tileTags.Clear(); tileIcons.Clear();
            var colony = MainGameController.Instance?.Colony;
            if (colony != null) lastHydroSig = colony.HydroSignature();
            for (int i = 0; i < StarshipInteriorLayout.BayCount; i++)
            {
                var b = StarshipInteriorLayout.Effective(i, colony);
                float x0 = GridX0 + b.Bay * bayW + 4f, x1 = GridX0 + (b.Bay + 1) * bayW - 4f;
                float y1 = gy1 - b.Deck * deckH - 4f, y0 = gy1 - (b.Deck + 1) * deckH + 4f;
                BuildTile(art, i, b, new Vector2(x0, y0), new Vector2(x1, y1));
            }

            // Engine skirt hover zone + label.
            var skirt = NewImage("EngineSkirtZone", art, new Color(0, 0, 0, 0.001f));
            Anchor(skirt.rectTransform, Vector2.zero, Vector2.zero, new Vector2(SkirtX0 + 4, gy0), new Vector2(SkirtX1 - 4, gy1));
            skirtFrame = NewImage("Frame", skirt.rectTransform, new Color(Red.r, Red.g, Red.b, 0.55f));
            Stretch(skirtFrame.rectTransform);
            skirtFrame.raycastTarget = false;
            skirtFrame.type = Image.Type.Simple;
            MakeFrameOnly(skirtFrame);
            var sIcon = NewRaw("Icon", skirt.rectTransform, IconFor(StarshipBayKind.EngineSkirt));
            Anchor(sIcon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-22, 6), new Vector2(22, 50));
            var sLabel = NewText("Label", skirt.rectTransform, "ENGINE\nSKIRT", 14f, FontStyles.Bold, White);
            sLabel.alignment = TextAlignmentOptions.Center;
            Anchor(sLabel.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, -48), new Vector2(0, 0));
            var sTag = NewText("Tag", skirt.rectTransform, "UNUSABLE", 11f, FontStyles.Bold, Red);
            sTag.alignment = TextAlignmentOptions.Center;
            Anchor(sTag.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, -74), new Vector2(0, -50));
            skirt.gameObject.AddComponent<StarshipBayHover>().Init(this, 99);
        }

        void BuildTile(RectTransform art, int index, StarshipBay b, Vector2 min, Vector2 max)
        {
            Color fill = b.Locked ? CardNavy : (b.HydroKit || b.HydroRack) ? new Color(0.08f, 0.16f, 0.10f, 1f) : (b.QuartersKit || b.Quarters) ? new Color(0.08f, 0.13f, 0.20f, 1f) : new Color(0.16f, 0.13f, 0.12f, 1f);
            var tile = NewImage("Bay_" + index, art, fill);
            Anchor(tile.rectTransform, Vector2.zero, Vector2.zero, min, max);
            tile.raycastTarget = true;

            if (b.Packed)
            {
                // Hazard stripe along the bottom of packed bays.
                var stripe = NewRaw("Stripe", tile.rectTransform, StripeTexture());
                stripe.raycastTarget = false;
                Anchor(stripe.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 0), new Vector2(0, 7));
                stripe.uvRect = new Rect(0, 0, (max.x - min.x) / 16f, 1);
            }
            else
            {
                var bar = NewImage("Accent", tile.rectTransform, KindColor(b.Kind));
                bar.raycastTarget = false;
                Anchor(bar.rectTransform, new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, 0), new Vector2(5, 0));
            }

            var frame = NewImage("Frame", tile.rectTransform, FrameColor(b));
            Stretch(frame.rectTransform);
            frame.raycastTarget = false;
            MakeFrameOnly(frame);
            tileFrames.Add(frame);

            var icon = NewRaw("Icon", tile.rectTransform, IconFor(b.Kind));
            icon.raycastTarget = false;
            Anchor(icon.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(12, -20), new Vector2(52, 20));
            tileIcons.Add(icon);

            var name = NewText("Name", tile.rectTransform, b.Name, 15f, FontStyles.Bold, White);
            name.alignment = TextAlignmentOptions.BottomLeft;
            name.enableAutoSizing = true; name.fontSizeMin = 10f; name.fontSizeMax = 15f;
            Anchor(name.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(58, 0), new Vector2(-4, 26));
            tileNames.Add(name);
            var subT = NewText("Sub", tile.rectTransform, b.Sub, 11.5f, FontStyles.Normal, new Color(0.78f, 0.86f, 0.95f, 1f));
            subT.alignment = TextAlignmentOptions.TopLeft;
            subT.textWrappingMode = TextWrappingModes.Normal;
            Anchor(subT.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(58, -30), new Vector2(-4, -1));
            tileSubs.Add(subT);

            TagBits(b, out string tag, out Color tagColor);
            var tagT = NewText("Tag", tile.rectTransform, tag, 9.5f, FontStyles.Bold, tagColor);
            tagT.alignment = TextAlignmentOptions.TopRight;
            Anchor(tagT.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -16), new Vector2(-6, -3));
            tileTags.Add(tagT);

            tile.gameObject.AddComponent<StarshipBayHover>().Init(this, index);
        }

        static void TagBits(StarshipBay b, out string tag, out Color color)
        {
            if (b.Locked) { tag = "LOCKED"; color = Cyan; return; }
            if (b.Packed) { tag = "PACKED"; color = Orange; return; }
            if (b.Kind == StarshipBayKind.HydroponicsRack) { tag = "ONLINE"; color = GrowGreen; return; }
            if (b.HydroKit) { tag = "READY"; color = GrowGreen; return; }
            if (b.Quarters) { tag = "QUARTERS"; color = Sky; return; }
            if (b.QuartersKit) { tag = b.Sub.StartsWith("Fitting") ? "FITTING" : "FIT BUNKS"; color = Sky; return; }
            if (b.IsWorkshop) { tag = "WORKSHOP"; color = Yellow; return; }
            if (b.IsWorkshopKit) { tag = b.Sub.Contains("fitted") ? "FITTING" : "WORKSHOP"; color = Yellow; return; }
            tag = "PACKED"; color = Orange;
        }

        void RefreshTiles()
        {
            var colony = MainGameController.Instance?.Colony;
            if (colony != null) lastHydroSig = colony.HydroSignature();
            if (subtitle != null)
                subtitle.text = $"50 m × 9 m, lying on its side  ·  <b>{(colony != null ? colony.ShipBunks() : MainGameData.ShipStartBunks)} bunks aboard</b> ({colony?.CrewQuartersFittedCount() ?? 0} quarters fitted)  ·  cargo hold brought the colony kit";
            if (tileNames.Count != StarshipInteriorLayout.BayCount) return;
            for (int i = 0; i < StarshipInteriorLayout.BayCount; i++)
            {
                var b = StarshipInteriorLayout.Effective(i, colony);
                if (tileNames[i] != null) tileNames[i].text = b.Name;
                if (tileSubs[i] != null) tileSubs[i].text = b.Sub;
                TagBits(b, out string tag, out Color tagColor);
                if (tileTags[i] != null) { tileTags[i].text = tag; tileTags[i].color = tagColor; }
                if (tileIcons[i] != null) tileIcons[i].texture = IconFor(b.Kind);
                if (tileFrames[i] != null && i != hovered) tileFrames[i].color = FrameColor(b);
            }
            SetInfo(hovered);
        }

        internal void OnBayClicked(int index)
        {
            if (index < 0 || index >= StarshipInteriorLayout.BayCount) return;
            var colony = MainGameController.Instance?.Colony;
            var bay = StarshipInteriorLayout.Effective(index, colony);
            if (bay.Packed)
            {
                SetInfo(index);
                if (infoStatus != null)
                    infoStatus.text = "<color=#FF6B1A><b>PACKED</b></color>  Clearing cargo isn't available yet";
                return;
            }
            if (index == MainGameColony.WorkshopBayIndex && colony != null)
            {
                if (colony.WorkshopState == MainGameHydroRackState.ReadyToFit)
                {
                    pinned = -1;
                    if (!colony.TryStartWorkshopFit(out string wReason))
                    {
                        SetInfo(index);
                        if (infoStatus != null) infoStatus.text = $"<color=#E63946><b>CAN'T FIT</b></color>  {wReason}";
                        return;
                    }
                    RefreshTiles();
                    SetInfo(index);
                    if (infoStatus != null) infoStatus.text = $"<color=#FFD23F><b>FITTING</b></color>  {MainGameColony.WorkshopMineralCost} Materials spent · {colony.WorkshopHoursTotal} crew-hours";
                    return;
                }
                SetInfo(index);
                return;
            }
            int quartersSlot = MainGameColony.CrewQuartersForBay(index);
            if (bay.QuartersKit && colony != null && quartersSlot >= 0
                && colony.CrewQuartersStateOf(quartersSlot) == MainGameHydroRackState.ReadyToFit)
            {
                pinned = -1;
                if (!colony.TryStartCrewQuartersFit(quartersSlot, out string qReason))
                {
                    SetInfo(index);
                    if (infoStatus != null)
                        infoStatus.text = $"<color=#E63946><b>CAN'T FIT</b></color>  {qReason}";
                    return;
                }
                RefreshTiles();
                SetInfo(index);
                if (infoStatus != null)
                    infoStatus.text = $"<color=#FFD23F><b>FITTING</b></color>  {MainGameData.CrewQuartersMineralCost} Materials spent · {colony.CrewQuartersWeeksTotalOf(quartersSlot)} crew-hours, with a Builder inside the ship";
                return;
            }
            if (bay.QuartersKit || bay.Quarters) { pinned = -1; SetInfo(index); return; }
            int rack = MainGameColony.HydroRackForBay(index);
            if (bay.HydroRack && rack >= 0)
            {
                pinned = index;
                SetInfo(index);
                return;
            }
            if (!bay.HydroKit || colony == null || rack < 0 || colony.HydroRackStateOf(rack) != MainGameHydroRackState.ReadyToFit) { SetInfo(index); return; }
            if (!colony.TryStartHydroRackFit(rack, out string reason))
            {
                pinned = index;
                SetInfo(index);
                if (infoStatus != null)
                    infoStatus.text = $"<color=#E63946><b>CAN'T FIT</b></color>  {reason}";
                return;
            }
            pinned = index;
            RefreshTiles();
            SetInfo(index);
            if (infoStatus != null)
                infoStatus.text = $"<color=#FFD23F><b>FITTING</b></color>  {MainGameColony.HydroFitCost(rack)} Materials spent · {colony.HydroRackWeeksTotalOf(rack)} crew-hours, with a Builder inside the ship";
        }

        /// <summary>" · waiting, needs a Builder or Generalist inside the ship" while the ship fit-out has nobody on it.</summary>
        static string ShipFitWaitSuffix(MainGameColony colony)
        {
            string why = colony != null ? colony.ShipFitWaitText() : "";
            return string.IsNullOrEmpty(why) ? "" : $" · <color=#FF9F43>{why}</color>";
        }

        void SetUpgradeButton(int shownIndex, MainGameColony colony)
        {
            if (upgradeBtn == null) return;
            int rack = MainGameColony.HydroRackForBay(shownIndex);
            bool show = colony != null && rack >= 0 && colony.CanUpgradeHydroRack(rack);
            upgradeBtn.gameObject.SetActive(show);
            if (infoBodyRt != null) infoBodyRt.offsetMin = new Vector2(14, show ? 120 : 54);
            if (!show) return;
            int level = colony.HydroRackLevelOf(rack);
            upgradeLabel.text = $"UPGRADE TO {MainGameColony.HydroLevelName(level + 1).ToUpperInvariant()}\n<size=75%>{MainGameColony.HydroUpgradeCost(level)} Materials · " +
                $"{MainGameData.BuildTimeText(MainGameColony.HydroUpgradeCrewHours(level), 1)}\n{MainGameColony.HydroBaseMeals(level + 1)} meals + {MainGameColony.PerDay(MainGameColony.HydroWaterFor(level + 1))} water a day</size>";
        }

        /// <summary>Upgrade button: raise the shown online rack one level (PK item 32 (a2)).</summary>
        internal void OnUpgradeClicked()
        {
            var colony = MainGameController.Instance?.Colony;
            int rack = MainGameColony.HydroRackForBay(pinned);
            if (colony == null || rack < 0) return;
            if (!colony.TryStartHydroRackUpgrade(rack, out string reason))
            {
                SetInfo(pinned);
                if (infoStatus != null)
                    infoStatus.text = $"<color=#E63946><b>CAN'T UPGRADE</b></color>  {reason}";
                return;
            }
            RefreshTiles();
            SetInfo(pinned);
            if (infoStatus != null)
                infoStatus.text = $"<color=#FFD23F><b>UPGRADING</b></color>  {colony.HydroRackWeeksTotalOf(rack)} crew-hours, with a Builder inside the ship. The rack keeps growing meanwhile.";
        }

        // ── Procedural art ───────────────────────────────────────────────────

        static float NoseHalf(float x)
        {
            float t = Mathf.Clamp01((x - NoseX0) / (NoseX1 - NoseX0));
            return HullR * Mathf.Pow(Mathf.Max(0f, 1f - (1f - t) * (1f - t)), 0.62f);
        }

        static float HalfAt(float x)
        {
            if (x < NoseX0 || x > SkirtX1) return -1f;
            return x < NoseX1 ? NoseHalf(x) : HullR;
        }

        static Texture2D HullTexture()
        {
            if (hullTex != null) return hullTex;
            var tex = new Texture2D(HullW, HullH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "StarshipCutaway" };
            var px = new Color32[HullW * HullH];
            Color clear = new Color(0, 0, 0, 0);
            Color shieldA = new Color(0.07f, 0.075f, 0.085f, 1f), shieldB = new Color(0.12f, 0.125f, 0.14f, 1f);
            Color flap = new Color(0.2f, 0.21f, 0.23f, 1f);
            Color glow = new Color(Cyan.r, Cyan.g, Cyan.b, 0.22f);
            for (int y = 0; y < HullH; y++)
            {
                float fy = y + 0.5f;
                float dy = fy - HullCy;
                for (int x = 0; x < HullW; x++)
                {
                    float fx = x + 0.5f;
                    Color c = clear;
                    float hw = HalfAt(fx);
                    float ad = Mathf.Abs(dy);
                    if (hw >= 0f && ad <= hw)
                    {
                        float edge = hw - ad;
                        bool belly = dy < 0f;
                        float shellT = belly ? Shield : Shell;
                        bool inNose = fx < NoseX1;
                        if (edge < shellT || (inNose && edge < shellT + 2f && fx < NoseX0 + 24f))
                        {
                            if (belly)
                                c = (((int)(fx / 9f) + (int)(fy / 9f)) & 1) == 0 ? shieldA : shieldB; // heat-shield tiles
                            else
                            {
                                float k = 0.78f + 0.22f * Mathf.Clamp01(edge / shellT) + 0.04f * Mathf.Sin(fx * 0.08f);
                                c = new Color(Steel.r * k, Steel.g * k, Steel.b * k, 1f);
                            }
                        }
                        else if (Mathf.Abs(fx - NoseX1) < 3f || Mathf.Abs(fx - SkirtX0) < 3f)
                            c = Steel; // bulkheads
                        else if (inNose)
                        {
                            float g = 0.5f + 0.5f * (dy / HullR);
                            c = Color.Lerp(DeepNavy, Navy, g);
                            // Crew windows along the upper nose.
                            if (dy > HullR * 0.3f && dy < HullR * 0.5f && fx > NoseX0 + 46f && fx < NoseX0 + 112f && ((int)(fx - NoseX0) % 22) < 10)
                                c = new Color(Cyan.r, Cyan.g, Cyan.b, 1f) * 0.85f;
                        }
                        else if (fx > SkirtX0)
                        {
                            // Hazard hatch + three Raptor bells (side view).
                            bool hatch = (((int)((fx + fy) / 12f)) & 1) == 0;
                            c = hatch ? new Color(0.2f, 0.07f, 0.08f, 1f) : new Color(0.1f, 0.05f, 0.06f, 1f);
                            float bx = (fx - SkirtX0) / (SkirtX1 - SkirtX0);
                            for (int e = -1; e <= 1; e++)
                            {
                                float ecy = e * HullR * 0.55f;
                                float bw = 10f + 38f * Mathf.Clamp01((bx - 0.45f) / 0.55f);
                                if (bx > 0.3f && Mathf.Abs(dy - ecy) < bw && bx < 0.98f)
                                {
                                    float shade = 0.28f + 0.25f * (1f - Mathf.Abs(dy - ecy) / bw);
                                    c = new Color(shade, shade * 0.95f, shade * 0.9f, 1f);
                                }
                            }
                        }
                        else
                            c = DeepNavy; // cut-open barrel
                    }
                    else if (hw >= 0f)
                    {
                        float over = ad - hw;
                        // Forward and aft flaps (side view wedges).
                        if (fx > NoseX0 + 96f && fx < NoseX1 + 10f && over < (fx - NoseX0 - 96f) * 0.4f && over < 34f) c = flap;
                        else if (fx > SkirtX0 - 70f && fx < SkirtX1 - 30f && over < Mathf.Min(48f, (fx - SkirtX0 + 70f) * 0.5f, (SkirtX1 - 30f - fx) * 1.2f)) c = flap;
                        else if (over < 4f) c = glow;
                    }
                    px[y * HullW + x] = c;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            hullTex = tex;
            return tex;
        }

        static Texture2D stripeTex;
        static Texture2D StripeTexture()
        {
            if (stripeTex != null) return stripeTex;
            var t = new Texture2D(16, 8, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 16; x++)
                    t.SetPixel(x, y, ((x + y) % 16) < 8 ? Orange : DeepNavy);
            t.Apply();
            stripeTex = t;
            return t;
        }

        static Texture2D IconFor(StarshipBayKind kind)
        {
            if (Icons.TryGetValue(kind, out var t) && t != null) return t;
            const int S = 64;
            t = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[S * S];
            void Fill(int x0, int y0, int x1, int y1, Color c)
            {
                for (int y = Mathf.Max(0, y0); y < Mathf.Min(S, y1); y++)
                    for (int x = Mathf.Max(0, x0); x < Mathf.Min(S, x1); x++) px[y * S + x] = c;
            }
            void Box(int x0, int y0, int x1, int y1, int w, Color c)
            {
                Fill(x0, y0, x1, y0 + w, c); Fill(x0, y1 - w, x1, y1, c); Fill(x0, y0, x0 + w, y1, c); Fill(x1 - w, y0, x1, y1, c);
            }
            void Line(int x0, int y0, int x1, int y1, int w, Color c)
            {
                int n = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0));
                for (int i = 0; i <= n; i++)
                {
                    int x = x0 + (x1 - x0) * i / Mathf.Max(1, n), y = y0 + (y1 - y0) * i / Mathf.Max(1, n);
                    Fill(x - w / 2, y - w / 2, x + (w + 1) / 2, y + (w + 1) / 2, c);
                }
            }
            switch (kind)
            {
                case StarshipBayKind.PackedCargo: // stacked crates
                    Box(6, 6, 34, 34, 4, Orange); Line(8, 8, 32, 32, 3, Orange); Line(8, 32, 32, 8, 3, Orange);
                    Box(32, 6, 58, 30, 4, Orange); Box(18, 32, 46, 58, 4, Orange); Fill(18, 43, 46, 47, Orange);
                    break;
                case StarshipBayKind.CrewDeck: // stacked sleep pods
                    for (int i = 0; i < 3; i++) { Box(6, 6 + i * 19, 58, 22 + i * 19, 3, Cyan); Fill(10, 10 + i * 19, 20, 18 + i * 19, White); }
                    break;
                case StarshipBayKind.RestBay: // bunk + medical cross
                    Fill(6, 14, 58, 20, Cyan); Fill(6, 8, 10, 30, Cyan); Fill(54, 8, 58, 26, Cyan); Fill(10, 20, 22, 26, White);
                    Fill(32, 34, 40, 60, Red); Fill(23, 43, 49, 51, Red);
                    break;
                case StarshipBayKind.Lounge: // two seats
                    for (int i = 0; i < 2; i++) { int o = i * 28; Fill(6 + o, 16, 30 + o, 24, Yellow); Fill(6 + o, 24, 12 + o, 50, Yellow); Fill(8 + o, 6, 12 + o, 16, Yellow); Fill(26 + o, 6, 30 + o, 16, Yellow); }
                    break;
                case StarshipBayKind.Bridge: // console + window
                    Box(6, 30, 58, 58, 4, Cyan); Fill(14, 38, 50, 50, new Color(Cyan.r, Cyan.g, Cyan.b, 0.35f));
                    Fill(10, 8, 54, 16, White); Fill(18, 16, 22, 30, White); Fill(42, 16, 46, 30, White);
                    break;
                case StarshipBayKind.CrewQuartersKit: // stacked bunks with a plus
                case StarshipBayKind.CrewQuarters:
                    for (int i = 0; i < 3; i++) { Box(6, 6 + i * 19, 58, 22 + i * 19, 3, Sky); Fill(10, 10 + i * 19, 20, 18 + i * 19, White); Fill(24, 12 + i * 19, 52, 16 + i * 19, new Color(Sky.r, Sky.g, Sky.b, 0.55f)); }
                    break;
                case StarshipBayKind.HydroponicsKit: // packed tray ready to unfold
                case StarshipBayKind.HydroponicsRack: // grow trays
                    Fill(8, 10, 56, 16, GrowGreen); Fill(8, 28, 56, 34, GrowGreen); Fill(8, 46, 56, 52, GrowGreen);
                    Fill(14, 16, 18, 28, White); Fill(14, 34, 18, 46, White);
                    Fill(28, 18, 50, 26, new Color(GrowGreen.r, GrowGreen.g, GrowGreen.b, 0.55f));
                    Fill(28, 36, 50, 44, new Color(GrowGreen.r, GrowGreen.g, GrowGreen.b, 0.55f));
                    break;
                default: // engine bell
                    for (int y = 6; y < 58; y++) { int hw2 = 6 + (58 - y) * 20 / 52; Fill(32 - hw2, y, 32 + hw2, y + 1, Red); }
                    Fill(24, 52, 40, 60, White);
                    break;
            }
            t.SetPixels(px);
            t.Apply();
            Icons[kind] = t;
            return t;
        }

        // ── UI helpers ───────────────────────────────────────────────────────

        static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static Image NewImage(string name, Transform parent, Color c)
        {
            var rt = NewRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = c;
            return img;
        }

        static RawImage NewRaw(string name, Transform parent, Texture tex)
        {
            var rt = NewRect(name, parent);
            var ri = rt.gameObject.AddComponent<RawImage>();
            ri.texture = tex;
            ri.raycastTarget = false;
            return ri;
        }

        TextMeshProUGUI NewText(string name, Transform parent, string text, float size, FontStyles style, Color c)
        {
            var rt = NewRect(name, parent);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = c;
            t.richText = true;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            return t;
        }

        static void Anchor(RectTransform rt, Vector2 aMin, Vector2 aMax, Vector2 offMin, Vector2 offMax)
        {
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = offMin; rt.offsetMax = offMax;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        }

        /// <summary>Turn a filled Image into a 2 px frame by covering it with four edge strips.</summary>
        static void MakeFrameOnly(Image img)
        {
            img.enabled = false;
            var rt = img.rectTransform;
            var go = img.gameObject;
            var edges = go.GetComponent<FrameEdges>() ?? go.AddComponent<FrameEdges>();
            edges.Build(rt, img);
        }
    }

    /// <summary>Four 2 px strips that follow the colour of a hidden source Image (bay frames).</summary>
    public sealed class FrameEdges : MonoBehaviour
    {
        Image source;
        readonly Image[] strips = new Image[4];
        Color last = new(-1, -1, -1, -1);

        public void Build(RectTransform rt, Image src)
        {
            source = src;
            for (int i = 0; i < 4; i++)
            {
                var go = new GameObject("Edge" + i, typeof(RectTransform), typeof(Image));
                go.transform.SetParent(rt, false);
                var r = (RectTransform)go.transform;
                var im = go.GetComponent<Image>();
                im.raycastTarget = false;
                strips[i] = im;
                switch (i)
                {
                    case 0: r.anchorMin = new Vector2(0, 0); r.anchorMax = new Vector2(1, 0); r.offsetMin = Vector2.zero; r.offsetMax = new Vector2(0, 2); break;
                    case 1: r.anchorMin = new Vector2(0, 1); r.anchorMax = new Vector2(1, 1); r.offsetMin = new Vector2(0, -2); r.offsetMax = Vector2.zero; break;
                    case 2: r.anchorMin = new Vector2(0, 0); r.anchorMax = new Vector2(0, 1); r.offsetMin = Vector2.zero; r.offsetMax = new Vector2(2, 0); break;
                    default: r.anchorMin = new Vector2(1, 0); r.anchorMax = new Vector2(1, 1); r.offsetMin = new Vector2(-2, 0); r.offsetMax = Vector2.zero; break;
                }
            }
            Sync();
        }

        void LateUpdate() => Sync();

        void Sync()
        {
            if (source == null || source.color == last) return;
            last = source.color;
            foreach (var s in strips) if (s != null) s.color = last;
        }
    }

    /// <summary>Hover a bay to show its name and description; click the Hydroponics kit to fit it.</summary>
    public sealed class StarshipBayHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        MainGameStarshipInteriorUI owner;
        int index;

        public void Init(MainGameStarshipInteriorUI ui, int bayIndex) { owner = ui; index = bayIndex; }
        public void OnPointerEnter(PointerEventData e) { if (owner != null) owner.OnHover(index, true); }
        public void OnPointerExit(PointerEventData e) { if (owner != null) owner.OnHover(index, false); }
        public void OnPointerClick(PointerEventData e) { if (owner != null && e.button == PointerEventData.InputButton.Left) owner.OnBayClicked(index); }
    }
}
