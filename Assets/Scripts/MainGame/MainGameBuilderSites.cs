using System.Collections.Generic;
using GameDevTV.RTS.Player;
using TMPro;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-39: presentation for construction sites. A floating label over each pad ("Waiting for crew" /
    /// "Crew en route (Ava, Tomas)") and the radio callouts when a crew sets out and when it reaches the pad
    /// ("done" comes from the build finishing). Reads the colony; writes nothing to it.
    /// </summary>
    public sealed class MainGameBuilderSites : MonoBehaviour
    {
        const float PollSeconds = 0.25f;
        const float LabelLift = 7f;

        sealed class Entry
        {
            public BuilderSiteStatus Status;
            public string Text = "";
            public GameObject Go;
            public TextMeshPro Tmp;
        }

        static MainGameBuilderSites instance;
        readonly Dictionary<int, Entry> entries = new();
        readonly List<int> gone = new();
        float nextPoll;

        public static void Hook(MainGameController ctrl)
        {
            if (ctrl == null) return;
            if (instance == null)
            {
                var go = new GameObject("MainGameBuilderSites");
                instance = go.AddComponent<MainGameBuilderSites>();
            }
            instance.ClearAll();
        }

        void ClearAll()
        {
            foreach (var e in entries.Values)
                if (e.Go != null) Destroy(e.Go);
            entries.Clear();
        }

        void OnDestroy()
        {
            ClearAll();
            if (instance == this) instance = null;
        }

        void Update()
        {
            // PK item 36: builders walk in real time (Time.deltaTime already carries 2x/4x and is 0 while paused).
            if (MainGameController.IsActive && MainGameController.Instance != null && MainGameController.Instance.Colony != null)
            {
                var rtColony = MainGameController.Instance.Colony;
                rtColony.AdvanceBuilderWalk(MainGameTimeLapse.GameDelta); // PK item 37: colony clock seconds
                // t461u: cable laying runs on colony seconds too, in work hours only.
                if (MainGameTimeLapse.GameDelta > 0f && !MainGameWorkday.OffDuty && rtColony.AdvanceCableJob(MainGameTimeLapse.GameDelta))
                    MainGameController.Instance.StoryCheckAndAnnounce();
            }

            if (Time.unscaledTime < nextPoll) return;
            nextPoll = Time.unscaledTime + PollSeconds;
            var ctrl = MainGameController.Instance;
            var colony = ctrl != null ? ctrl.Colony : null;
            if (colony == null || !MainGameController.IsActive) { ClearAll(); return; }
            colony.PollCableStatus(); // t476u: the cable label says when the crew is walking, off duty or short-handed
            colony.RetryQueuedAutoCables(); // Fix #4: start auto-cables that waited for a free cable builder

            foreach (var site in colony.Board.Sites)
            {
                var status = colony.SiteStatus(site);
                string name = MainGameData.Get(site.Id).DisplayName;
                bool fresh = !entries.TryGetValue(site.Tile, out var e);
                if (fresh) { e = new Entry { Status = BuilderSiteStatus.WaitingForCrew }; entries[site.Tile] = e; }

                var crew = colony.SiteCrew(site.Tile);
                if (fresh || e.Status != status)
                {
                    // A brand-new pad starts quiet unless it was just crewed; saves loaded mid-build stay quiet.
                    bool fromWaiting = e.Status == BuilderSiteStatus.WaitingForCrew;
                    if (status == BuilderSiteStatus.CrewEnRoute && crew.Count > 0)
                        MainGameRadioChatter.OnBuildCrewEnRoute(crew, name);
                    else if (status == BuilderSiteStatus.Working && crew.Count > 0 && (!fresh || site.WeeksDone == 0) && (fromWaiting || e.Status == BuilderSiteStatus.CrewEnRoute))
                        MainGameRadioChatter.OnBuildCrewOnSite(crew, name);
                    e.Status = status;
                }

                string progress = SiteProgressLabel(colony, site);
                string text = status == BuilderSiteStatus.WaitingForCrew ? "Waiting for crew · " + progress
                    : status == BuilderSiteStatus.CrewEnRoute ? $"Crew en route ({colony.SiteCrewNames(site.Tile)}) · " + progress
                    : "Building · " + progress;
                SetLabel(ctrl, site.Tile, e, text, status);
            }

            gone.Clear();
            foreach (var kv in entries)
            {
                bool stillThere = false;
                foreach (var s in colony.Board.Sites) if (s.Tile == kv.Key) { stillThere = true; break; }
                if (!stillThere) gone.Add(kv.Key);
            }
            foreach (int t in gone)
            {
                if (entries[t].Go != null) Destroy(entries[t].Go);
                entries.Remove(t);
            }
        }

        /// <summary>
        /// Live pad progress, e.g. "12 of 48 crew-hours · 2 of 2 builders on site". Short of its crew:
        /// "12 of 48 crew-hours · needs 2 builders on the pad, 1 here".
        /// </summary>
        static string SiteProgressLabel(MainGameColony colony, MainGameSite site)
        {
            int total = Mathf.Max(1, Mathf.CeilToInt(MainGameColony.SiteWorkHoursTotal(site)));
            int done = Mathf.Clamp(Mathf.FloorToInt(site.WorkHours + 1e-3f), 0, total);
            int need = Mathf.Max(1, colony.BuildCrewSizeForSite(site)); // HGW-233: Ship Cargo drops need 1 builder
            var crew = colony.SiteCrew(site.Tile);
            int assigned = crew.Count;
            int here = 0;
            foreach (var c in crew)
                if (!(colony.BuilderTravelEnabled && c.WalkSecondsLeft > 0f)) here++;
            string hours = $"{done} of {total} crew-hours";
            if (colony.DustStormActive) hours += " · dust storm: 0.5x";
            if (assigned < need)
                return $"{hours} · needs {need} builder{(need == 1 ? "" : "s")} on the pad, {assigned} here";
            return $"{hours} · {here} of {need} builder{(need == 1 ? "" : "s")} on site";
        }

        static void SetLabel(MainGameController ctrl, int tile, Entry e, string text, BuilderSiteStatus status)
        {
            if (string.IsNullOrEmpty(text))
            {
                if (e.Go != null) Destroy(e.Go);
                e.Go = null; e.Tmp = null; e.Text = "";
                return;
            }
            if (e.Go == null)
            {
                e.Go = new GameObject("Build Site Label");
                var billboard = MainGameBillboardLabel.Ensure(e.Go);
                billboard.AnchorToGround = false;
                billboard.SetReadability(50f, 1.2f, 1.5f);
                e.Tmp = e.Go.AddComponent<TextMeshPro>();
                e.Tmp.fontSize = 7f;
                e.Tmp.fontStyle = FontStyles.Bold;
                e.Tmp.alignment = TextAlignmentOptions.Center;
                e.Tmp.textWrappingMode = TextWrappingModes.NoWrap;
                e.Tmp.outlineWidth = 0.28f;
                e.Tmp.outlineColor = new Color(0.1f, 0.07f, 0f, 1f);
                e.Tmp.raycastTarget = false;
                if (ctrl.TryGetCell(tile, out var cell))
                    e.Go.transform.position = ColonyTileGrid.CellToWorldOnGround(cell) + Vector3.up * LabelLift;
            }
            // Colony world labels sit metres above the pads; seen from inside the Starship / a building interior the
            // camera is close to them and they blow up across the screen ("Crew en route (Lena and..."). Hide them there.
            bool insideView = GameDevTV.RTS.UI.MainGameShipView3D.IsOpen || MainGameStarshipInterior.IsOpen
                || GameDevTV.RTS.UI.BuildingInteriorView.IsOpen || MainGameSpectate.IsInsideEnclosedInterior;
            if (e.Go.activeSelf == insideView) e.Go.SetActive(!insideView);
            e.Tmp.color = status == BuilderSiteStatus.CrewEnRoute
                ? new Color(1f, 0.88f, 0.3f, 1f)
                : status == BuilderSiteStatus.Working ? new Color(0.55f, 1f, 0.6f, 1f)
                : new Color(1f, 0.62f, 0.3f, 1f);
            if (e.Text != text) { e.Tmp.text = text; e.Text = text; }
        }
    }
}
