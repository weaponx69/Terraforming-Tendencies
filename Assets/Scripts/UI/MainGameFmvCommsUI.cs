using System.Collections.Generic;
using GameDevTV.RTS.MainGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// PK item 48 FMV Comms Briefings (Brian t746u-t747u, approved 2026-12-16; built t756u). A navy corner comms window,
    /// top-left under the resource bar, that streams a short Mission Director clip from StreamingAssets/FMV by URL (no
    /// WebGL boot bloat) with a live caption, Skip and Mute. Briefings queue and play one at a time, once per save.
    /// WebGL plays the .mp4 (Direct audio); desktop players and the Linux editor play the VP8 .webm (AudioSource).
    /// If the video or its audio can't play, the caption still shows for a few seconds.
    /// </summary>
    public class MainGameFmvCommsUI : MonoBehaviour
    {
        public static MainGameFmvCommsUI Instance { get; private set; }
        public static bool IsPlaying => Instance != null && Instance.current != null;

        /// <summary>True while the LIVE MISSION CONTROL panel is on screen.</summary>
        public static bool IsPanelVisible => Instance != null && Instance.panelRt != null && Instance.panelRt.gameObject.activeInHierarchy;
        /// <summary>Right edge of the comms panel in canvas units from the left (panel x 16, width VideoW + 2 * Pad).</summary>
        public const float PanelRightX = 16f + VideoW + Pad * 2f;

        const float VideoW = 352f, VideoH = 198f, Pad = 8f;
        const float StartDelay = 2.5f;        // let MainGame finish booting before the first check
        const float EndLinger = 0.6f;          // auto-dismiss after the clip ends
        const float PrepareTimeout = 6f;       // no video by then: caption-only
        const float CaptionOnlySeconds = 8f;

        static readonly Color PanelNavy = new(0.043f, 0.086f, 0.157f, 0.97f);   // #0B1628
        static readonly Color HeaderNavy = new(0.075f, 0.149f, 0.259f, 1f);    // #132642
        static readonly Color Cyan = new(0.45f, 0.85f, 1f, 1f);
        static readonly Color Amber = new(1f, 0.78f, 0.28f, 1f);

        /// <summary>
        /// FMV loudness vs the rest of the game (Brian t758u). The clips are mastered at about -12 LUFS; the crew radio clips
        /// sit near -25 to -29 LUFS and play at SFX x 0.9. 0.22 x the SFX slider puts the Mission Director level with the radio.
        /// </summary>
        public const float FmvVolume = 0.22f;

        static bool muted;

        readonly Queue<MainGameFmvBriefingData.Briefing> queue = new();
        MainGameFmvBriefingData.Briefing current;
        MainGameColony seenColony;
        float activeSince = -1f;
        float nextPoll;
        float endAt = -1f;
        float prepareDeadline = -1f;
        bool captionOnly;
        bool started;
        readonly Dictionary<string, float> startedAt = new();

        RectTransform panelRt;
        RawImage view;
        TextMeshProUGUI caption, offline, muteLabel, liveDot;
        RenderTexture rt;
        VideoPlayer vp;
        AudioSource audioSrc;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureExists()
        {
            if (GameDevTV.RTS.Utilities.TTFastBoot.InBootScene) return;
            Ensure();
        }

        static MainGameFmvCommsUI Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject(nameof(MainGameFmvCommsUI));
            return go.AddComponent<MainGameFmvCommsUI>();
        }

        /// <summary>Queue one briefing. <paramref name="force"/> plays it even if this save already saw it (debug / screenshot check).</summary>
        public static bool PlayBriefing(string id, bool force = false)
        {
            var b = MainGameFmvBriefingData.Get(id);
            if (b == null) return false;
            var ui = Ensure();
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            if (!force && col != null && col.FmvBriefingPlayed(id)) return false;
            col?.MarkFmvBriefingPlayed(id);
            ui.queue.Enqueue(b);
            return true;
        }

        /// <summary>Stop the current clip (Skip button).</summary>
        public static void SkipCurrent() { if (Instance != null) Instance.Finish(); }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            // Old radio audio never talks over a briefing: the radio holds while one plays and drops the
            // crew/CAPCOM lines that say the same thing (mara-open, ship-battery-low, Science Lab build-done, dust).
            MainGameRadioChatter.FmvBriefingActive = () => Instance != null && Instance.current != null;
            MainGameRadioChatter.FmvCoversKey = CoversRadioKey;
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                MainGameRadioChatter.FmvBriefingActive = () => false;
                MainGameRadioChatter.FmvCoversKey = _ => false;
            }
            if (rt != null) { rt.Release(); Destroy(rt); }
        }

        void Update()
        {
            bool live = MainGameController.IsActive && MainGameController.Instance.Colony != null && !MainMenuUI.IsOpen;
            if (!live)
            {
                if (current != null) Finish();
                queue.Clear();
                activeSince = -1f;
                seenColony = null;
                return;
            }

            var col = MainGameController.Instance.Colony;
            LayoutPanel();
            if (activeSince < 0f) activeSince = Time.unscaledTime;
            if (col != seenColony) { seenColony = col; nextPoll = 0f; }

            // HGW-195: don't stack LIVE MISSION CONTROL on top of an open briefing card; it plays once the card is closed.
            var hudNow = MainGameHUD.Instance;
            bool briefingOpen = hudNow != null && hudNow.BriefingBlocksClicks;
            // Camp switch / Continue (Brian 2026-12-19: "the video's still playing"): the reloaded scene boots a fresh landing
            // colony (step 0, nothing played) and only applies the saved camp once the board is ready, which can take longer
            // than StartDelay. Polling that placeholder colony queued the touchdown intro (and marked it played on a colony
            // that is thrown away), so it played on every switch. Wait until no snapshot is pending, the scene is not about to
            // reload, and no restore is running.
            bool loadPending = MainGameSaveSlots.PendingLoad != null || MainGameSaveSlots.SceneReloadPending
                || MainGameSaveSlots.ApplyingSnapshot;
            if (loadPending) activeSince = Time.unscaledTime; // restart the boot delay once the saved camp is in
            if (!loadPending && !briefingOpen && Time.unscaledTime - activeSince >= StartDelay && Time.unscaledTime >= nextPoll)
            {
                nextPoll = Time.unscaledTime + 0.5f;
                CheckTriggers(col);
            }

            if (current == null)
            {
                // HGW-407: wait for a cutscene to close before the comms panel starts.
                if (queue.Count > 0 && !MainGameMilestoneCutsceneUI.IsOpen) Begin(queue.Dequeue());
                return;
            }

            if (!captionOnly && prepareDeadline > 0f && Time.unscaledTime > prepareDeadline && (vp == null || !vp.isPlaying))
                GoCaptionOnly();
            // Fallback when loopPointReached is missed: the clip stopped on its own after it started.
            if (!captionOnly && started && endAt < 0f && vp != null && !vp.isPlaying && !vp.isPaused) endAt = Time.unscaledTime + EndLinger;
            if (endAt > 0f && Time.unscaledTime >= endAt) Finish();
            if (!captionOnly && started && vp != null && view != null && view.texture != rt && vp.frame > 0) view.texture = rt;
            ApplyVolume(); // follows the pause-menu SFX slider while a clip plays
            if (liveDot != null) liveDot.alpha = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 3f));
        }

        /// <summary>HGW-407: stack the comms panel under the Objective Box.</summary>
        void LayoutPanel()
        {
            if (panelRt == null) return;
            float def = -(MainGameUiLayout.BannerHeight + 14f);
            float top = def;
            var parent = panelRt.parent as RectTransform;
            if (parent != null && MainGameObjectiveBoxUI.TryGetVisibleBounds(out Vector3 bl, out _))
            {
                float scale = parent.lossyScale.y > 0.0001f ? parent.lossyScale.y : 1f;
                float fromTop = (Screen.height - bl.y) / scale;
                top = Mathf.Min(def, -fromTop - 12f);
            }
            if (Mathf.Abs(panelRt.anchoredPosition.y - top) > 0.01f)
                panelRt.anchoredPosition = new Vector2(panelRt.anchoredPosition.x, top);
        }

        void LateUpdate()
        {
            if (panelRt != null && panelRt.gameObject.activeSelf) LayoutPanel();
        }

        public static bool TryGetPanelBottom(out Vector3 bottomLeft)
        {
            bottomLeft = Vector3.zero;
            if (!IsPanelVisible) return false;
            var corners = new Vector3[4];
            Instance.panelRt.GetWorldCorners(corners);
            bottomLeft = corners[0];
            return true;
        }

        // ── Triggers (read-only polling of colony state) ─────────────────

        void CheckTriggers(MainGameColony col)
        {
            if (!col.FmvBriefingsTracked)
            {
                // A save from before item 48: never replay moments the player already passed, and never the touchdown.
                col.MarkFmvBriefingPlayed(MainGameFmvBriefingData.TouchdownFindIce);
                foreach (var b in MainGameFmvBriefingData.All)
                    if (IsDue(col, b.Id)) col.MarkFmvBriefingPlayed(b.Id);
                col.MarkFmvBriefingsTracked();
                return;
            }
            foreach (var b in MainGameFmvBriefingData.All)
                if (!col.FmvBriefingPlayed(b.Id) && IsDue(col, b.Id)) PlayBriefing(b.Id);
        }

        static bool IsDue(MainGameColony col, string id)
        {
            switch (id)
            {
                case MainGameFmvBriefingData.TouchdownFindIce:
                    return col.MainGameStep == 0 && !col.HasSurveyedIce();
                case MainGameFmvBriefingData.PowerBatteryWarning:
                    return col.ShipBatteryLowNow();
                case MainGameFmvBriefingData.ScienceLabResearch:
                    return col.ScienceLabCount > 0;
                case MainGameFmvBriefingData.PressurizedRoverPlanetMap:
                    return col.Research != null && col.Research.IsUnlocked(MainGameResearchId.PressurizedRover);
                // PK item 62: same moment as the Pressurized Rover briefing; listed after it in All, so it queues right behind it.
                case MainGameFmvBriefingData.ResourceFuelRequirements:
                    return col.Research != null && col.Research.IsUnlocked(MainGameResearchId.PressurizedRover);
                case MainGameFmvBriefingData.FirstDustStorm:
                    // Same moment the crew's "dust storm incoming" call fires (3 weeks out), or the storm itself.
                    return col.DustStormActive || (col.StormLandWeek >= 0 && col.StormLandWeek > col.Week && col.StormLandWeek - col.Week <= 3);
                case MainGameFmvBriefingData.EarthIndependence:
                    return MainGameEarthDependence.EarthNeedCount(col) == 0;
                // PK item 52: the Terraforming chapter starts after Earth Independence / Keep Playing.
                case MainGameFmvBriefingData.WarmingMars:
                    // HGW-407: play once the Science Lab stands, so it doesn't talk over the Waste Recycler / Science Lab steps.
                    // HGW-407 pass 3: wait until the Objective Box reaches the Greenhouse Gas Factory step.
                    if (col.CurrentEra == MarsEra.FrontierLanding && !col.IsBuiltOrBuilding(MainGameBuildingId.RegolithProcessor)) return false;
                    return col.TerraformChapterActive && (col.ScienceLabCount > 0 || col.CurrentEra != MarsEra.FrontierLanding);
            }
            return false;
        }

        // ── Old radio audio (no doubled voices) ───────────────────────────

        /// <summary>The briefing a radio line duplicates, or null. Keys from MainGameRadioChatter / MainGameShipBattery.</summary>
        static string BriefingForRadioKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (key == "mara-open") return MainGameFmvBriefingData.TouchdownFindIce;
            if (key == "ship-battery-low") return MainGameFmvBriefingData.PowerBatteryWarning;
            if (key.StartsWith("build-done-Science", System.StringComparison.Ordinal)) return MainGameFmvBriefingData.ScienceLabResearch;
            if (key == "dust-incoming" || key == "dust-here") return MainGameFmvBriefingData.FirstDustStorm;
            return null;
        }

        /// <summary>True when a briefing is playing, queued, just played (2 min) or about to fire for this radio key.</summary>
        static bool CoversRadioKey(string key)
        {
            var ui = Instance;
            string id = BriefingForRadioKey(key);
            if (id == null || ui == null) return false;
            if (ui.current != null && ui.current.Id == id) return true;
            foreach (var q in ui.queue) if (q.Id == id) return true;
            if (ui.startedAt.TryGetValue(id, out float t) && Time.unscaledTime - t < 120f) return true;
            var mc = MainGameController.Instance;
            var col = mc != null ? mc.Colony : null;
            return col != null && col.FmvBriefingsTracked && !col.FmvBriefingPlayed(id) && IsDue(col, id);
        }

        // ── Playback ─────────────────────────────────────────────────────

        static string UrlFor(MainGameFmvBriefingData.Briefing b)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return Application.streamingAssetsPath + "/FMV/" + b.File + ".mp4";
#else
            return System.IO.Path.Combine(Application.streamingAssetsPath, "FMV", b.File + ".webm");
#endif
        }

        void Begin(MainGameFmvBriefingData.Briefing b)
        {
            EnsureBuilt();
            current = b;
            startedAt[b.Id] = Time.unscaledTime;
            MainGameRadioChatter.YieldToFmv(); // cut any crew/CAPCOM voice + Quindar mid-air; drop queued duplicates
            captionOnly = false;
            started = false;
            endAt = -1f;
            prepareDeadline = Time.unscaledTime + PrepareTimeout;
            ClearTexture();
            caption.text = MainGameUiText.SanitizeForTmp(CaptionFor(b));
            offline.gameObject.SetActive(false);
            panelRt.gameObject.SetActive(true);
            LayoutPanel();
            ApplyMute();
            vp.Stop();
            // HGW-407 pass 3: the recorded Science Lab line names Sabatier fuel; while the Objective Box asks for
            // another research step, show the matching caption over the speaker portrait instead.
            if (b.Id == MainGameFmvBriefingData.ScienceLabResearch && CaptionFor(b) != b.Caption)
            {
                GoCaptionOnly();
                return;
            }
            vp.url = UrlFor(b);
            vp.Prepare();
        }

        void OnPrepared(VideoPlayer p)
        {
            if (current == null || captionOnly) return;
            ApplyMute();
            p.Play();
            started = true;
            prepareDeadline = -1f;
            if (audioSrc != null && !audioSrc.isPlaying && p.audioOutputMode == VideoAudioOutputMode.AudioSource) audioSrc.Play();
        }

        void OnEnded(VideoPlayer p)
        {
            if (current != null && endAt < 0f) endAt = Time.unscaledTime + EndLinger;
        }

        void OnError(VideoPlayer p, string message)
        {
            Debug.LogWarning("[MainGameFmvCommsUI] Video failed (" + (current != null ? current.Id : "?") + "): " + message);
            if (current != null) GoCaptionOnly();
        }

        void GoCaptionOnly()
        {
            captionOnly = true;
            prepareDeadline = -1f;
            if (vp != null) vp.Stop();
            ClearTexture();
            ShowPoster();
            offline.gameObject.SetActive(poster == null);
            endAt = Time.unscaledTime + CaptionOnlySeconds;
        }

        void Finish()
        {
            if (vp != null) vp.Stop();
            if (audioSrc != null) audioSrc.Stop();
            current = null;
            endAt = -1f;
            prepareDeadline = -1f;
            captionOnly = false;
            if (panelRt != null) panelRt.gameObject.SetActive(false);
        }

        void ToggleMute()
        {
            muted = !muted;
            ApplyMute();
        }

        void ApplyMute()
        {
            if (muteLabel != null) muteLabel.text = muted ? "UNMUTE" : "MUTE";
            if (vp == null) return;
            if (audioSrc != null) audioSrc.mute = muted;
            if (vp.audioOutputMode == VideoAudioOutputMode.Direct && vp.controlledAudioTrackCount > 0) vp.SetDirectAudioMute(0, muted);
            ApplyVolume();
        }

        /// <summary>Game SFX slider (AudioManager, default 0.85) x <see cref="FmvVolume"/>; same level for AudioSource and WebGL Direct.</summary>
        static float PlaybackVolume()
        {
            var audio = GameDevTV.RTS.Audio.AudioManager.Instance;
            return (audio != null ? audio.SfxVolume : 0.85f) * FmvVolume;
        }

        void ApplyVolume()
        {
            if (vp == null) return;
            float vol = PlaybackVolume();
            if (audioSrc != null && !Mathf.Approximately(audioSrc.volume, vol)) audioSrc.volume = vol;
            if (vp.audioOutputMode == VideoAudioOutputMode.Direct && vp.controlledAudioTrackCount > 0) vp.SetDirectAudioVolume(0, vol);
        }

        Texture2D poster;

        static string CaptionFor(MainGameFmvBriefingData.Briefing b)
        {
            if (b.Id != MainGameFmvBriefingData.ScienceLabResearch) return b.Caption;
            var col = MainGameController.Instance != null ? MainGameController.Instance.Colony : null;
            var step = MainGameGuidance.AgeOneResearchStep(col);
            if (step == MainGameResearchId.None) return b.Caption;
            string name = MainGameResearch.DisplayName(step);
            return $"The Science Lab is online. Open Research and start {name} to grow this colony.";
        }

        void ShowPoster()
        {
            if (poster == null) poster = Resources.Load<Texture2D>("UI/comms_portrait");
            if (view != null && poster != null) view.texture = poster;
        }

        void ClearTexture()
        {
            if (rt == null) return;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(true, true, new Color(0.02f, 0.04f, 0.08f, 1f));
            RenderTexture.active = prev;
            ShowPoster(); // HGW-407 pass 3: never a blank portrait while the clip loads
        }

        // ── Build ────────────────────────────────────────────────────────

        void EnsureBuilt()
        {
            if (panelRt != null) return;

            rt = new RenderTexture(640, 360, 0, RenderTextureFormat.ARGB32) { name = "FMV Comms RT" };
            rt.Create();

            vp = gameObject.AddComponent<VideoPlayer>();
            vp.playOnAwake = false;
            vp.isLooping = false;
            vp.source = VideoSource.Url;
            vp.renderMode = VideoRenderMode.RenderTexture;
            vp.targetTexture = rt;
            vp.aspectRatio = VideoAspectRatio.FitInside;
            vp.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
            vp.skipOnDrop = true;
#if UNITY_WEBGL && !UNITY_EDITOR
            vp.audioOutputMode = VideoAudioOutputMode.Direct; // WebGL video audio is Direct only
            vp.controlledAudioTrackCount = 1;
            vp.EnableAudioTrack(0, true);
#else
            audioSrc = gameObject.AddComponent<AudioSource>();
            audioSrc.playOnAwake = false;
            audioSrc.spatialBlend = 0f;
            vp.audioOutputMode = VideoAudioOutputMode.AudioSource;
            vp.controlledAudioTrackCount = 1;
            vp.EnableAudioTrack(0, true);
            vp.SetTargetAudioSource(0, audioSrc);
#endif
            vp.prepareCompleted += OnPrepared;
            vp.loopPointReached += OnEnded;
            vp.errorReceived += OnError;

            var canvasGo = new GameObject("FMV Comms Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1135; // under the Power advisor (1140) and the pause menu (1400)
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            DontDestroyOnLoad(canvasGo);

            // Panel: top-left, just under the resource bar.
            var panel = new GameObject("FMV Comms", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            panel.transform.SetParent(canvasGo.transform, false);
            panelRt = panel.GetComponent<RectTransform>();
            panelRt.anchorMin = panelRt.anchorMax = new Vector2(0f, 1f);
            panelRt.pivot = new Vector2(0f, 1f);
            panelRt.anchoredPosition = new Vector2(16f, -(MainGameUiLayout.BannerHeight + 14f));
            panelRt.sizeDelta = new Vector2(VideoW + Pad * 2f, 300f);
            panel.GetComponent<Image>().color = PanelNavy;
            var border = panel.AddComponent<Outline>();
            border.effectColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.85f);
            border.effectDistance = new Vector2(2f, -2f);
            var v = panel.GetComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset((int)Pad, (int)Pad, (int)Pad, (int)Pad);
            v.spacing = 6f;
            v.childControlHeight = true;
            v.childControlWidth = true;
            v.childForceExpandHeight = false;
            v.childForceExpandWidth = true;
            panel.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Header bar
            var header = new GameObject("Header", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            header.transform.SetParent(panel.transform, false);
            header.GetComponent<Image>().color = HeaderNavy;
            header.GetComponent<LayoutElement>().preferredHeight = 28f;
            var hl = header.GetComponent<HorizontalLayoutGroup>();
            hl.padding = new RectOffset(8, 4, 2, 2);
            hl.spacing = 6f;
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = true;
            liveDot = MakeText(header.transform, 14f, FontStyles.Bold, Amber);
            liveDot.text = "LIVE";
            liveDot.GetComponent<LayoutElement>().preferredWidth = 36f;
            var title = MakeText(header.transform, 14f, FontStyles.Bold, Cyan);
            title.text = "MISSION CONTROL | <color=#FFC847>INCOMING COMMS</color>";
            title.enableAutoSizing = true;
            title.fontSizeMin = 10f;
            title.fontSizeMax = 14f;
            title.overflowMode = TextOverflowModes.Ellipsis;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.GetComponent<LayoutElement>().flexibleWidth = 1f;

            // Video viewport (16:9)
            var frame = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            frame.transform.SetParent(panel.transform, false);
            frame.GetComponent<Image>().color = new Color(Cyan.r, Cyan.g, Cyan.b, 0.35f);
            var fle = frame.GetComponent<LayoutElement>();
            fle.preferredHeight = VideoH + 2f;
            fle.preferredWidth = VideoW + 2f;
            var viewGo = new GameObject("Video", typeof(RectTransform), typeof(RawImage));
            viewGo.transform.SetParent(frame.transform, false);
            var vrt = viewGo.GetComponent<RectTransform>();
            vrt.anchorMin = Vector2.zero;
            vrt.anchorMax = Vector2.one;
            vrt.offsetMin = new Vector2(1f, 1f);
            vrt.offsetMax = new Vector2(-1f, -1f);
            view = viewGo.GetComponent<RawImage>();
            view.texture = rt;
            view.raycastTarget = false;
            offline = MakeText(frame.transform, 13f, FontStyles.Bold, new Color(Cyan.r, Cyan.g, Cyan.b, 0.8f));
            offline.alignment = TextAlignmentOptions.Center;
            var ort = offline.rectTransform;
            ort.anchorMin = Vector2.zero;
            ort.anchorMax = Vector2.one;
            ort.offsetMin = ort.offsetMax = Vector2.zero;
            offline.text = "VIDEO LINK DOWN\nAUDIO-TEXT ONLY";
            offline.gameObject.SetActive(false);

            // Caption
            caption = MakeText(panel.transform, 14f, FontStyles.Normal, new Color(0.9f, 0.95f, 1f, 1f));
            caption.GetComponent<LayoutElement>().preferredWidth = VideoW;

            // Controls row: Mute left, Skip right
            var row = new GameObject("Controls", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(panel.transform, false);
            row.GetComponent<LayoutElement>().preferredHeight = 26f;
            var rl = row.GetComponent<HorizontalLayoutGroup>();
            rl.spacing = 8f;
            rl.childAlignment = TextAnchor.MiddleLeft;
            rl.childControlWidth = true;
            rl.childControlHeight = true;
            rl.childForceExpandWidth = false;
            rl.childForceExpandHeight = true;
            var muteBtn = MakeButton(row.transform, "MUTE", out muteLabel, 84f);
            muteBtn.onClick.AddListener(ToggleMute);
            var spacer = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
            spacer.transform.SetParent(row.transform, false);
            spacer.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var skipBtn = MakeButton(row.transform, "SKIP  >>", out _, 96f);
            skipBtn.onClick.AddListener(SkipCurrent);
            skipBtn.GetComponent<Image>().color = new Color(0.62f, 0.42f, 0.06f, 1f);
            var skipOutline = skipBtn.gameObject.AddComponent<Outline>();
            skipOutline.effectColor = new Color(Amber.r, Amber.g, Amber.b, 0.9f);
            skipOutline.effectDistance = new Vector2(1f, -1f);

            panel.SetActive(false);
        }

        static TextMeshProUGUI MakeText(Transform parent, float size, FontStyles style, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.Normal;
            return t;
        }

        static Button MakeButton(Transform parent, string label, out TextMeshProUGUI text, float w)
        {
            var go = new GameObject("Button " + label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = new Color(0.12f, 0.24f, 0.45f, 1f);
            var le = go.GetComponent<LayoutElement>();
            le.preferredWidth = w;
            le.minWidth = w;
            le.preferredHeight = 22f;
            text = MakeText(go.transform, 12f, FontStyles.Bold, Color.white);
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            var trt = text.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = trt.offsetMax = Vector2.zero;
            text.text = label;
            return go.GetComponent<Button>();
        }
    }
}
