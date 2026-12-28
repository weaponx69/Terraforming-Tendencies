using GameDevTV.RTS.MainGame;
using GameDevTV.RTS.UI.Containers;
using UnityEngine;
using UnityEngine.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// HGW-388 (Brian 2026-12-28): visual guided walkthrough. Pulses a gold/cyan outline around the ONE thing to click
    /// next (hand card, hand scroll arrow, Research node, Planet Map button / rover / sector / Found) instead of adding
    /// text. UI only: never changes gameplay, balance, sickness or satisfaction, and never blocks clicks.
    /// </summary>
    public sealed class MainGameGuideSpotlight : MonoBehaviour
    {
        enum Kind { None, HandCard, ResearchCard, ResearchNode, PlanetMapButton, MapBuildRover, MapSector, MapFound }

        struct Target
        {
            public Kind Kind;
            public string CardKey;
            public MainGameResearchId Node;
            public int Sector;
        }

        static MainGameGuideSpotlight instance;
        Canvas canvas;
        RectTransform frame;
        readonly Image[] edges = new Image[4];
        readonly Image[] glow = new Image[4];
        RectTransform current;
        Target shown;
        /// <summary>Debug/verification: what the spotlight is pointing at right now.</summary>
        public static string CurrentTargetLabel { get; private set; } = "";

        static readonly Color Gold = new(1f, 0.80f, 0.20f, 1f);
        static readonly Color Cyan = new(0.25f, 0.95f, 1f, 1f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("MainGameGuideSpotlight");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MainGameGuideSpotlight>();
        }

        void Awake()
        {
            instance = this;
            var cgo = new GameObject("GuideSpotlightCanvas", typeof(RectTransform), typeof(Canvas));
            cgo.transform.SetParent(transform, false);
            canvas = cgo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 6100; // above the Research panel (5000) and Planet Map (1350)
            var scaler = cgo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;

            var fgo = new GameObject("GuideSpotlightFrame", typeof(RectTransform));
            fgo.transform.SetParent(cgo.transform, false);
            frame = (RectTransform)fgo.transform;
            frame.anchorMin = frame.anchorMax = Vector2.zero;
            frame.pivot = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < 4; i++)
            {
                glow[i] = MakeEdge(frame, "Glow" + i);
                edges[i] = MakeEdge(frame, "Edge" + i);
            }
            frame.gameObject.SetActive(false);
        }

        static Image MakeEdge(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            return img;
        }

        void LateUpdate()
        {
            current = null;
            var colony = MainGameController.IsActive ? MainGameController.Instance?.Colony : null;
            if (colony != null && colony.TerraformChapterActive && !colony.ContractCancelled
                && !MainGameSpectate.IsActive && !PauseMenuUI.IsOpen
                && !(MainGameHUD.Instance != null && MainGameHUD.Instance.BriefingBlocksClicks && !MainGamePlanetMapUI.IsShowing)
                && !GameOverUI.AnyVisible)
            {
                var t = Choose(colony);
                current = Resolve(colony, t);
                shown = t;
            }
            if (current == null)
            {
                if (frame.gameObject.activeSelf) frame.gameObject.SetActive(false);
                CurrentTargetLabel = "";
                return;
            }
            Draw(current);
        }


        // ── What to point at ─────────────────────────────────────────────────────
        static bool HasSite(MainGameColony c, MainGameBuildingId id)
        {
            foreach (var s in c.Board.Sites) if (s.Id == id) return true;
            return false;
        }

        static bool BuiltOrQueued(MainGameColony c, MainGameBuildingId id) => c.CountFinished(id) > 0 || HasSite(c, id);

        static Target Card(string key) => new Target { Kind = Kind.HandCard, CardKey = key };

        static Target Choose(MainGameColony c)
        {
            // 1. Crisis / recovery (highest priority). Sickness and waste rules are untouched; this only points.
            int sick = c.CountState(ColonistState.Sick);
            if (sick > 0 && c.WantsOutbreakProtocolCard())
                return Card("Outbreak Protocol");

            int wasteNeed = c.Roster.Count * MainGameData.WastePerColonistPerDay;
            bool wasteTrouble = c.WasteBacklog >= MainGameData.WasteStorage / 2
                || (c.WasteCapacityPerDay < wasteNeed && c.WasteBacklog > 0)
                || (c.WasteRecyclerOfflineCount > 0 && c.WasteBacklog > 0);
            if (wasteTrouble && !HasSite(c, MainGameBuildingId.WasteRecycler))
                return Card("Waste Recycler");

            // 2. Age I progression & research chain.
            if (c.CurrentEra != MarsEra.FrontierLanding) return default;
            var r = c.Research;

            if (!BuiltOrQueued(c, MainGameBuildingId.ScienceLab))
                return Card("Science Lab");

            if (c.ScienceLabCount > 0 && r != null)
            {
                MainGameResearchId next = MainGameResearchId.None;
                foreach (var id in new[] { MainGameResearchId.RegolithProcessing, MainGameResearchId.SabatierFuel,
                                           MainGameResearchId.PressurizedRover, MainGameResearchId.GreenhouseGasFactories })
                {
                    if (!r.IsUnlocked(id)) { next = id; break; }
                }
                if (next != MainGameResearchId.None && r.Active == MainGameResearchId.None)
                {
                    if (MainGameResearchPickerUI.IsOpen)
                        return new Target { Kind = Kind.ResearchNode, Node = next };
                    return new Target { Kind = Kind.ResearchCard, CardKey = "Research" };
                }

                if (r.IsUnlocked(MainGameResearchId.RegolithProcessing)
                    && c.GetStock(MainGameResourceId.Iron) < 10
                    && !BuiltOrQueued(c, MainGameBuildingId.RegolithProcessor))
                    return Card("Regolith Processor");

                if (r.IsUnlocked(MainGameResearchId.PressurizedRover) && c.FoundedCampCount < 2)
                    return PlanetMapTarget(c);

                if (r.IsUnlocked(MainGameResearchId.GreenhouseGasFactories)
                    && c.ActiveGhgFactoryCount == 0 && c.GhgFactorySitesCount == 0 && c.GhgFactoryBuiltCount == 0)
                    return Card("GHG Factory");
            }

            long pop = System.Math.Max(c.PlanetaryPopulation, c.Colonists);
            if (pop < 50 && c.TotalBeds() <= c.Colonists + 1)
                return Card("Modular Habitat Dome");

            return default;
        }

        static Target PlanetMapTarget(MainGameColony c)
        {
            if (!MainGamePlanetMapUI.IsShowing) return new Target { Kind = Kind.PlanetMapButton };
            if (!c.HasRover) return new Target { Kind = Kind.MapBuildRover };
            var map = MainGamePlanetMapUI.Instance;
            int sel = map != null ? map.GuideSelected : -1;
            if (sel > 0 && sel < c.PlanetSectors.Count && !c.PlanetSectors[sel].Founded && IsNeighborOfFounded(c, sel))
                return new Target { Kind = Kind.MapFound, Sector = sel };
            for (int i = 1; i < c.PlanetSectors.Count; i++)
                if (!c.PlanetSectors[i].Founded && IsNeighborOfFounded(c, i) && MainGameColony.VehicleFor(i) == MainGameVehicle.PressurizedRover)
                    return new Target { Kind = Kind.MapSector, Sector = i };
            for (int i = 1; i < c.PlanetSectors.Count; i++)
                if (!c.PlanetSectors[i].Founded && IsNeighborOfFounded(c, i))
                    return new Target { Kind = Kind.MapSector, Sector = i };
            return default;
        }

        static bool IsNeighborOfFounded(MainGameColony c, int index)
        {
            if (index < 0 || index >= MainGamePlanetData.Sectors.Length) return false;
            foreach (int n in MainGamePlanetData.Sectors[index].Neighbors)
                if (n >= 0 && n < c.PlanetSectors.Count && c.PlanetSectors[n].Founded) return true;
            return false;
        }

        RectTransform Resolve(MainGameColony c, Target t)
        {
            switch (t.Kind)
            {
                case Kind.HandCard:
                case Kind.ResearchCard:
                {
                    // While a full-screen panel is open the hand is covered: point inside the panel instead.
                    if (MainGamePlanetMapUI.IsShowing) return null;
                    if (MainGameResearchPickerUI.IsOpen) return null;
                    var bar = BottomBarActionsUI.GuideInstance;
                    if (bar == null || !bar.GuideHandVisible) return null;
                    if (!bar.GuideFindHandCard(t.CardKey, out var rt, out int side)) return null;
                    if (side != 0)
                    {
                        var arrow = bar.GuideScrollArrow(side);
                        if (arrow == null) return null;
                        CurrentTargetLabel = "arrow" + (side < 0 ? "<<" : ">>") + " for " + t.CardKey;
                        return arrow;
                    }
                    CurrentTargetLabel = "card " + t.CardKey;
                    return rt;
                }
                case Kind.ResearchNode:
                {
                    var p = MainGameResearchPickerUI.Instance;
                    var rt = p != null && MainGameResearchPickerUI.IsOpen ? p.GuideRowFor(t.Node) : null;
                    CurrentTargetLabel = rt != null ? "research node " + t.Node : "";
                    return rt;
                }
                case Kind.PlanetMapButton:
                {
                    if (MainGameResearchPickerUI.IsOpen) return null;
                    var rt = MainGamePlanetMapUI.Instance?.GuideOpenButton;
                    CurrentTargetLabel = rt != null ? "Planet Map button" : "";
                    return rt;
                }
                case Kind.MapBuildRover:
                {
                    var rt = MainGamePlanetMapUI.Instance?.GuideBuildRoverButton;
                    CurrentTargetLabel = rt != null ? "Build pressurized rover" : "";
                    return rt;
                }
                case Kind.MapFound:
                {
                    var rt = MainGamePlanetMapUI.Instance?.GuideFoundButton;
                    CurrentTargetLabel = rt != null ? "Found camp" : "";
                    return rt;
                }
                case Kind.MapSector:
                {
                    var rt = MainGamePlanetMapUI.Instance?.GuideSectorTile(t.Sector);
                    CurrentTargetLabel = rt != null ? "sector " + t.Sector : "";
                    return rt;
                }
            }
            return null;
        }

        // ── Drawing: outline sits just OUTSIDE the target so it never covers its text ──
        readonly Vector3[] corners = new Vector3[4];

        void Draw(RectTransform target)
        {
            target.GetWorldCorners(corners);
            var srcCanvas = target.GetComponentInParent<Canvas>();
            Camera cam = srcCanvas != null && srcCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? srcCanvas.worldCamera : null;
            Vector2 bl = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 tr = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            if (tr.x - bl.x < 2f || tr.y - bl.y < 2f)
            {
                frame.gameObject.SetActive(false);
                return;
            }
            if (!frame.gameObject.activeSelf) frame.gameObject.SetActive(true);

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5.2f);
            // Gold inner edge + cyan outer glow (never blended, so it never turns green), both pulsing.
            float pad = 4f + 3f * pulse;
            float thick = 3f + 1.5f * pulse;
            float glowThick = thick + 6f + 5f * pulse;

            frame.anchoredPosition = (bl + tr) * 0.5f;
            Vector2 size = (tr - bl) + new Vector2(pad, pad) * 2f;
            frame.sizeDelta = size;

            Color edgeCol = Gold; edgeCol.a = 0.7f + 0.3f * pulse;
            Color glowCol = Cyan; glowCol.a = 0.25f + 0.45f * pulse;
            PlaceRing(edges, size, thick, edgeCol);
            PlaceRing(glow, size + new Vector2(thick, thick) * 2f, glowThick * 0.5f, glowCol);
        }

        static void PlaceRing(Image[] ring, Vector2 size, float thick, Color col)
        {
            float w = size.x, h = size.y;
            // 0 left, 1 right, 2 bottom, 3 top (outer edges flush with size + thick)
            Set(ring[0], new Vector2(-w * 0.5f - thick * 0.5f, 0f), new Vector2(thick, h + thick * 2f), col);
            Set(ring[1], new Vector2(w * 0.5f + thick * 0.5f, 0f), new Vector2(thick, h + thick * 2f), col);
            Set(ring[2], new Vector2(0f, -h * 0.5f - thick * 0.5f), new Vector2(w, thick), col);
            Set(ring[3], new Vector2(0f, h * 0.5f + thick * 0.5f), new Vector2(w, thick), col);
        }

        static void Set(Image img, Vector2 pos, Vector2 size, Color col)
        {
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            img.color = col;
        }
    }
}
