using UnityEngine;
using System.Collections;

namespace GameDevTV.RTS.Audio
{
    /// <summary>
    /// Manages the game's background music (BGM) and audio loop systems.
    /// Uses DontDestroyOnLoad to persist across scenes (Main Menu -> Gameplay) seamlessly.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        private static AudioManager instance;
        public static AudioManager Instance
        {
            get
            {
                if (instance == null)
                {
                    // Create persistent Audio Manager if not present
                    GameObject go = new GameObject("AudioManager");
                    instance = go.AddComponent<AudioManager>();
                    DontDestroyOnLoad(go);
                }
                return instance;
            }
        }

        private AudioSource musicSource;
        // Music moods (2026-12-20): calm is musicSource; crisis and dust storm each get their own looping source.
        private AudioSource crisisSource;
        private AudioSource dustStormSource;
        private AudioClip calmClip;
        private AudioClip crisisClip;
        private AudioClip dustStormClip;
        private MusicMood currentMood = MusicMood.Calm;
        private MusicMood candidateMood = MusicMood.Calm;
        private float candidateMoodSince;
        private float nextMoodCheck;
        private readonly float[] moodWeights = { 1f, 0f, 0f };
        private readonly float[] moodFrom = { 1f, 0f, 0f };
        private readonly float[] moodTo = { 1f, 0f, 0f };
        private float crossfadeElapsed;
        private bool crossfading;
        private float masterLevel;      // current music master, including the startup fade-in
        private bool musicPaused;

        // Epic themes (Brian 2026-12-25: "Just put it in the game. I still want the game music to change with the game though."):
        // Opening Title theme on the main menu / title screen and the opening landing intro; End Credits theme on the
        // Living Planet victory. Both sit on their own sources and duck the dynamic mood mix underneath, so the
        // calm / crisis / dust storm music keeps running and comes back when the theme fades out.
        private AudioSource openingSource;
        private AudioSource endCreditsSource;
        private AudioClip openingClip;
        private AudioClip endCreditsClip;
        private float openingWeight;
        private float endCreditsWeight;
        private bool openingWanted;
        private bool endCreditsWanted;
        private bool bootOpeningActive = true;   // opening theme from app start until the first run's landing intro is done
        private bool menuSeenThisBoot;
        private float bootOpeningSince = -1f;
        private float menuClosedAt = -1f;
        private float landingSeenAt = -1f;
        private const float BootMenuWaitSeconds = 3f;        // menu spawns right after the scene loads; wait a moment for it
        private const float LandingIntroWaitSeconds = 6f;    // landing card queues ~1.2 s after the run starts
        private const float LandingIntroHoldSeconds = 12f;   // keep the opening theme over the landing card this long at most
        /// <summary>Seconds for the epic themes to fade in or out against the dynamic in-game music.</summary>
        public const float ThemeCrossfadeSeconds = 3f;

        /// <summary>Background music moods. Dust storm beats crisis; crisis beats calm.</summary>
        public enum MusicMood { Calm = 0, Crisis = 1, DustStorm = 2 }

        /// <summary>Seconds for a full crossfade from one track to another.</summary>
        public const float CrossfadeSeconds = 4f;
        /// <summary>A new mood must hold this long (real seconds) before the music follows, so brief flickers do not switch tracks.</summary>
        public const float MoodHoldSeconds = 2f;
        private const float MoodCheckSeconds = 0.5f;
        /// <summary>HGW-315: corporation Faith under this counts as low (same level the guidance panel calls "Faith low").</summary>
        public const int LowFaithLevel = 35;

        /// <summary>The track the music is currently on or fading to.</summary>
        public MusicMood CurrentMusicMood => currentMood;
        private AudioSource soundEffectSource;
        private AudioClip hexHoverClip;
        private AudioClip tileSnapClip;
        private AudioClip placeClickClip;
        private Coroutine fadeCoroutine;
        private float targetVolume = 0.5f; // Music master (0–1)
        private float sfxVolume = 0.85f;   // SFX master (0–1)
        private bool setupComplete;

        private const string PrefMusic = "tt_music_volume";
        private const string PrefSfx = "tt_sfx_volume";

        public float MusicVolume => targetVolume;
        public float SfxVolume => sfxVolume;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void OnStartup()
        {
            // Forces AudioManager instantiation and music playback immediately on startup
            var activeInstance = Instance;
        }

        private void Awake()
        {
            if (instance == null)
            {
                instance = this;
                DontDestroyOnLoad(gameObject);
                SetupAudio();
            }
            else if (instance != this)
            {
                Destroy(gameObject);
            }
        }

        private void SetupAudio()
        {
            targetVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMusic, 0.5f));
            sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefSfx, 0.85f));

            if (musicSource == null)
            {
                musicSource = gameObject.AddComponent<AudioSource>();
                musicSource.loop = true;
                musicSource.playOnAwake = false;
                musicSource.spatialBlend = 0f; // 2D Stereo sound
                musicSource.volume = 0f; // Start at 0 for smooth fade-in
            }

            if (crisisSource == null) crisisSource = CreateMusicSource();
            if (dustStormSource == null) dustStormSource = CreateMusicSource();
            if (openingSource == null) openingSource = CreateMusicSource();
            if (endCreditsSource == null) endCreditsSource = CreateMusicSource();

            if (soundEffectSource == null)
            {
                soundEffectSource = gameObject.AddComponent<AudioSource>();
                soundEffectSource.playOnAwake = false;
                soundEffectSource.spatialBlend = 0f;
            }
            soundEffectSource.volume = sfxVolume;

            EnsureSfxClips();

            if (!setupComplete)
            {
                calmClip = Resources.Load<AudioClip>("Audio/Music/AtmosphericSoundtrack");
                crisisClip = Resources.Load<AudioClip>("Audio/Music/CrisisSoundtrack");
                dustStormClip = Resources.Load<AudioClip>("Audio/Music/DustStormSoundtrack");
                if (crisisClip == null) Debug.LogWarning("[AudioManager] Crisis music clip 'Audio/Music/CrisisSoundtrack' not found; the calm track stays on during crises.");
                if (dustStormClip == null) Debug.LogWarning("[AudioManager] Dust storm music clip 'Audio/Music/DustStormSoundtrack' not found; the calm track stays on during dust storms.");
                AudioClip bgm = calmClip;
                if (bgm != null)
                {
                    musicSource.clip = bgm;
                    musicSource.Play();
                    masterLevel = 0f;
                    FadeTo(targetVolume, 3f);
                    Debug.Log("[AudioManager] Atmospheric BGM started playing and fading in.");
                }
                else
                {
                    Debug.LogError("[AudioManager] Could not load BGM clip from Resources path 'Audio/Music/AtmosphericSoundtrack'.");
                }
                openingClip = Resources.Load<AudioClip>("Audio/Music/Theme_Opening_Williams_Epic");
                endCreditsClip = Resources.Load<AudioClip>("Audio/Music/Theme_EndCredits_Williams_Epic");
                if (openingClip == null) Debug.LogWarning("[AudioManager] Opening theme 'Audio/Music/Theme_Opening_Williams_Epic' not found.");
                if (endCreditsClip == null) Debug.LogWarning("[AudioManager] End credits theme 'Audio/Music/Theme_EndCredits_Williams_Epic' not found.");
                bootOpeningSince = Time.unscaledTime;
                setupComplete = true;
                UpdateThemeTargets();
                // Start on the Opening Title theme when it is wanted and available; it fades in with the master.
                if (openingWanted && openingClip != null)
                {
                    openingSource.clip = openingClip;
                    openingSource.time = 0f;
                    openingSource.Play();
                    openingWeight = 1f;
                    ApplyMusicMix();
                    Debug.Log("[AudioManager] Opening Title theme started.");
                }
            }
            else
            {
                ApplyMusicVolumeImmediate(targetVolume);
                if (soundEffectSource != null) soundEffectSource.volume = sfxVolume;
            }
        }

        private AudioSource CreateMusicSource()
        {
            var src = gameObject.AddComponent<AudioSource>();
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.volume = 0f;
            return src;
        }

        private void Update()
        {
            if (!setupComplete) return;
            if (Time.unscaledTime >= nextMoodCheck)
            {
                nextMoodCheck = Time.unscaledTime + MoodCheckSeconds;
                MusicMood wanted = DetectMusicMood();
                if (wanted != candidateMood)
                {
                    candidateMood = wanted;
                    candidateMoodSince = Time.unscaledTime;
                }
                if (candidateMood != currentMood && Time.unscaledTime - candidateMoodSince >= MoodHoldSeconds)
                    SwitchMood(candidateMood);
            }
            UpdateThemes();
            if (crossfading)
            {
                crossfadeElapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(crossfadeElapsed / CrossfadeSeconds);
                t = t * t * (3f - 2f * t); // smooth start and end
                for (int i = 0; i < 3; i++) moodWeights[i] = Mathf.Lerp(moodFrom[i], moodTo[i], t);
                if (crossfadeElapsed >= CrossfadeSeconds)
                {
                    crossfading = false;
                    StopSilentSources();
                }
                ApplyMusicMix();
            }
        }

        /// <summary>
        /// Which track fits the game right now (read-only; changes no game state).
        /// Outside the main game (menus) the calm track plays.
        /// </summary>
        public static MusicMood DetectMusicMood()
        {
            if (GameDevTV.RTS.UI.MainMenuUI.IsOpen) return MusicMood.Calm;
            var controller = GameDevTV.RTS.MainGame.MainGameController.Instance;
            if (controller == null || !controller.isActiveAndEnabled) return MusicMood.Calm;
            return ChooseMood(controller.Colony);
        }

        /// <summary>Pure rule: dust storm active -> DustStorm; otherwise a crisis -> Crisis; otherwise Calm.</summary>
        public static MusicMood ChooseMood(GameDevTV.RTS.MainGame.MainGameColony colony)
        {
            if (colony == null) return MusicMood.Calm;
            if (colony.DustStormActive) return MusicMood.DustStorm;
            // Prologue: crisis music only for an announced impending disaster or the storm-power contract grace.
            // Starting water and ship-battery shortfalls are normal prologue conditions, not a disaster.
            bool prologue = !colony.TerraformChapterActive && colony.MainGameStep < GameDevTV.RTS.MainGame.MainGameData.MainGameSteps;
            if (prologue)
            {
                if (colony.ImpendingHazards != null && colony.ImpendingHazards.Count > 0) return MusicMood.Crisis;
                if (colony.StormPowerGraceLeft >= 0) return MusicMood.Crisis;
                return MusicMood.Calm;
            }
            return IsCrisis(colony, out _) ? MusicMood.Crisis : MusicMood.Calm;
        }

        /// <summary>
        /// A crisis is any of the colony's existing urgent conditions:
        /// the contract was cancelled; the crew stopped working (satisfaction under the work threshold);
        /// the CONTRACT AT RISK grace period for storm power is running; someone is hungry or rations are under two weeks
        /// (MainGameColonistVoice.FoodLow); air reserve is under two weeks (MainGameColonistVoice.AirLow);
        /// the Atmosphere Processor has no power; anyone is sick; the ship battery has 24 h or less left or is empty
        /// (ShipBatteryAlertLevel 2 or more); or a power grid is short of kW.
        /// HGW-315 (Brian 2026-12-24: "the trouble music doesn't play when things get bad like it used to"): also when
        /// the Ship Grid or colony grid is short of kW; a finished building that needs power is not cabled; a reactor is
        /// scrammed; the ship battery is draining with under 48 h left (the power forecast / Best Power Routing window);
        /// the power early warning is active; oxygen or drinking water is under 3 weeks (early warnings); anyone is thirsty;
        /// a building is broken; corporation Faith is low (under 35); or a crisis or early-warning situation window is open.
        /// </summary>
        /// <summary>HGW-423: collect all active crisis causes with camp name and concrete fix so trouble music is never mysterious.</summary>
        public static System.Collections.Generic.List<string> ActiveCrisisReasons(GameDevTV.RTS.MainGame.MainGameColony c)
        {
            var list = new System.Collections.Generic.List<string>();
            if (c == null) return list;
            string camp = c.ActiveCamp != null ? c.ActiveCamp.Def.Name : "Colony";
            if (c.ContractCancelled) { list.Add($"{camp}: contract cancelled."); return list; }
            if (c.Roster.Count > 0 && !c.ColonistsWorking) list.Add($"{camp}: crew stopped working (low Satisfaction) — fix food, beds, or Commons.");
            if (c.StormPowerGraceLeft >= 0) list.Add($"{camp}: storm blackout — connect Windmill or reactor power.");
            if (GameDevTV.RTS.MainGame.MainGameColonistVoice.FoodLow(c))
            {
                int foodDays = c.Roster.Count > 0 ? c.Rations / System.Math.Max(1, c.Roster.Count) : 0;
                list.Add($"{camp}: {foodDays}d of food — build a Solar Greenhouse or Hydroponics, or send supplies.");
            }
            if (GameDevTV.RTS.MainGame.MainGameColonistVoice.AirLow(c))
                list.Add($"{camp}: air reserve low — check Atmosphere Processor power and ice supply.");
            if (GameDevTV.RTS.MainGame.MainGameColonistVoice.ProcessorUnpowered(c))
                list.Add($"{camp}: Atmosphere Processor unpowered — Connect Power to it.");
            int sickCount = 0;
            foreach (var p in c.Roster) if (p != null && p.SickWeeksLeft > 0) sickCount++;
            if (sickCount > 0)
            {
                string whyOb = c.WhyCannotStartOutbreakProtocol(c.ActiveCampIndex);
                string action = string.IsNullOrEmpty(whyOb) ? "play Outbreak Protocol card." : whyOb;
                list.Add($"{camp}: {sickCount} sick crew — {action}");
            }
            var sum = c.GetPowerSummary();
            if (sum != null)
            {
                if (sum.ScrammedReactors.Count > 0) list.Add($"{camp}: reactor scrammed — restart it in the Objective Box.");
                if (sum.UnconnectedConsumers.Count > 0) list.Add($"{camp}: {sum.UnconnectedConsumers.Count} building(s) not cabled — Connect Power.");
                if (sum.ShipShortKw > 0 || sum.ColonyShortKw > 0 || sum.SplitGridShortKw > 0)
                    list.Add($"{camp}: power short — add Windmill, Solar, or reactor.");
                else if (c.ShipBatteryAlertLevel() >= 2 && sum.ShipLoadKw > 0)
                    list.Add($"{camp}: ship battery low ({c.ShipBatteryPercent}%) — add generator power.");
            }
            if (c.HasUnheatedColdWaterSystem(out string freezeAdv))
                list.Add(freezeAdv);
            if (list.Count == 0 && IsCrisis(c, out string fallback) && !string.IsNullOrEmpty(fallback))
                list.Add($"{camp}: {fallback}.");
            return list;
        }

        public static bool IsCrisis(GameDevTV.RTS.MainGame.MainGameColony c, out string reason)
        {
            reason = null;
            if (c == null) return false;
            if (c.ContractCancelled) { reason = "contract cancelled"; return true; }
            if (c.Roster.Count > 0 && !c.ColonistsWorking) { reason = "crew stopped working"; return true; }
            if (c.StormPowerGraceLeft >= 0) { reason = "contract at risk (storm power)"; return true; }
            if (GameDevTV.RTS.MainGame.MainGameColonistVoice.FoodLow(c)) { reason = "food low or colonists hungry"; return true; }
            if (GameDevTV.RTS.MainGame.MainGameColonistVoice.AirLow(c)) { reason = "air low"; return true; }
            if (GameDevTV.RTS.MainGame.MainGameColonistVoice.ProcessorUnpowered(c)) { reason = "atmosphere processor unpowered"; return true; }
            foreach (var p in c.Roster)
                if (p != null && p.SickWeeksLeft > 0) { reason = "colonist sick"; return true; }
            var sum = c.GetPowerSummary();
            // An empty/low Starship battery is only a crisis when the Starship is actually short on power, or
            // colonists depend on it (it carries a load) while the colony grid is not healthy. A depleted backup
            // battery on a Starship with no load, next to a healthy colony grid, is not a crisis.
            if (c.ShipBatteryAlertLevel() >= 2)
            {
                bool shipShort = sum != null && sum.ShipShortKw > 0;
                bool shipCarriesLoad = sum != null && sum.ShipLoadKw > 0;
                bool colonyGridHealthy = sum != null && sum.ColonyShortKw <= 0;
                if (shipShort || (shipCarriesLoad && !colonyGridHealthy)) { reason = "ship battery low"; return true; }
            }
            if (sum != null && sum.SplitGridShortKw > 0) { reason = "power short"; return true; }
            if (sum != null && sum.ShipShortKw > 0) { reason = "ship grid short"; return true; }
            if (sum != null && sum.ColonyShortKw > 0) { reason = "colony grid short"; return true; }
            if (sum != null && sum.UnconnectedConsumers.Count > 0) { reason = "building not cabled to power"; return true; }
            if (sum != null && sum.ScrammedReactors.Count > 0) { reason = "reactor scrammed"; return true; }
            double battHours = c.ShipBatteryHoursLeft();
            if (c.ShipBatteryDrawKw() > 0 && c.ShipBatteryKwh > 0.0001 && battHours >= 0 && battHours < GameDevTV.RTS.MainGame.MainGameColony.PowerAdvisorHours)
            { reason = "ship battery draining"; return true; }
            if (c.EarlyPowerWarningActive(out _)) { reason = "power warning"; return true; }
            if (c.EarlyOxygenWarningActive()) { reason = "oxygen running low"; return true; }
            if (c.EarlyWaterWarningActive()) { reason = "water running low"; return true; }
            if (c.EarlyHydroponicsWarningActive()) { reason = "food growing short"; return true; }
            foreach (var p in c.Roster)
                if (p != null && p.Thirsty) { reason = "colonist thirsty"; return true; }
            if (c.Board != null)
                foreach (var t in c.Board.Tiles)
                    if (t != null && t.Broken) { reason = "building broken"; return true; }
            if (c.Faith < LowFaithLevel) { reason = "faith low"; return true; }
            var win = c.OpenDecisionWindow;
            if (win != null && (win.IsCrisis || GameDevTV.RTS.MainGame.MainGameEarlyWarnings.IsEarlyWarning(win.Kind)))
            { reason = "crisis situation window open"; return true; }
            return false;
        }

        private AudioSource SourceFor(MusicMood mood) =>
            mood == MusicMood.Crisis ? crisisSource : mood == MusicMood.DustStorm ? dustStormSource : musicSource;

        private AudioClip ClipFor(MusicMood mood) =>
            mood == MusicMood.Crisis ? crisisClip : mood == MusicMood.DustStorm ? dustStormClip : calmClip;

        private void SwitchMood(MusicMood mood)
        {
            if (ClipFor(mood) == null) mood = MusicMood.Calm; // missing track: stay calm
            if (mood == currentMood) return;
            var src = SourceFor(mood);
            var clip = ClipFor(mood);
            if (src == null || clip == null) return;
            if (src.clip != clip) src.clip = clip;
            if (!src.isPlaying)
            {
                src.time = 0f;
                src.Play();
                if (musicPaused) src.Pause();
            }
            currentMood = mood;
            for (int i = 0; i < 3; i++)
            {
                moodFrom[i] = moodWeights[i];
                moodTo[i] = i == (int)mood ? 1f : 0f;
            }
            crossfadeElapsed = 0f;
            crossfading = true;
            Debug.Log("[AudioManager] Music crossfading to " + mood + ".");
        }

        private void StopSilentSources()
        {
            for (int i = 0; i < 3; i++)
            {
                var src = SourceFor((MusicMood)i);
                if (src != null && moodWeights[i] <= 0.0001f && i != (int)currentMood && src.isPlaying)
                    src.Stop();
            }
        }

        private void ApplyMusicMix()
        {
            // Never play the opening/credits theme and a mood track together. Ducking left both audible during the fade.
            float themeWeight = Mathf.Clamp01(openingWeight + endCreditsWeight);
            float dynamicLevel = themeWeight > 0.001f ? 0f : masterLevel;
            if (musicSource != null) musicSource.volume = dynamicLevel * moodWeights[0];
            if (crisisSource != null) crisisSource.volume = dynamicLevel * moodWeights[1];
            if (dustStormSource != null) dustStormSource.volume = dynamicLevel * moodWeights[2];
            if (openingSource != null) openingSource.volume = masterLevel * openingWeight;
            if (endCreditsSource != null) endCreditsSource.volume = masterLevel * endCreditsWeight;
        }

        /// <summary>Which epic theme fits right now (read-only; changes no game state).</summary>
        private void UpdateThemeTargets()
        {
            bool menuOpen = GameDevTV.RTS.UI.MainMenuUI.IsOpen;
            float now = Time.unscaledTime;

            // Living Planet victory: the "A LIVING PLANET" victory screen, or the living_planet milestone cutscene.
            bool credits = false;
            var controller = GameDevTV.RTS.MainGame.MainGameController.Instance;
            var colony = controller != null ? controller.Colony : null;
            if (colony != null && colony.LivingPlanetCelebrated && GameDevTV.RTS.UI.GameOverUI.LivingPlanetVictoryVisible) credits = true;
            if (GameDevTV.RTS.MainGame.MainGameMilestoneCutsceneUI.ActiveClipId == "living_planet") credits = true;

            bool opening = false;
            if (!credits)
            {
                if (menuOpen)
                {
                    menuSeenThisBoot = true;
                    opening = true;
                }
                else if (bootOpeningActive)
                {
                    bool landingOpen = GameDevTV.RTS.MainGame.MainGameMilestoneCutsceneUI.ActiveClipId == "landing";
                    if (landingOpen && landingSeenAt < 0f) landingSeenAt = now;
                    if (menuSeenThisBoot)
                    {
                        if (menuClosedAt < 0f) menuClosedAt = now;
                        // Hold through the landing intro card, then hand off to the dynamic in-game music.
                        if (landingSeenAt >= 0f)
                        {
                            opening = landingOpen && now - landingSeenAt < LandingIntroHoldSeconds;
                            if (!opening) bootOpeningActive = false;
                        }
                        else
                        {
                            opening = now - menuClosedAt < LandingIntroWaitSeconds;
                            if (!opening) bootOpeningActive = false;
                        }
                    }
                    else
                    {
                        // Menu skipped (editor setting, ?play=1, blind bot): opening theme only over the landing intro.
                        if (landingSeenAt >= 0f)
                        {
                            opening = landingOpen && now - landingSeenAt < LandingIntroHoldSeconds;
                            if (!opening) bootOpeningActive = false;
                        }
                        else if (now - bootOpeningSince < BootMenuWaitSeconds) opening = true;
                        else bootOpeningActive = false;
                    }
                }
            }

            openingWanted = opening && openingClip != null;
            endCreditsWanted = credits && endCreditsClip != null;
        }

        private void UpdateThemes()
        {
            UpdateThemeTargets();
            float step = Time.unscaledDeltaTime / Mathf.Max(0.01f, ThemeCrossfadeSeconds);
            bool changed = false;
            changed |= StepTheme(openingSource, openingClip, openingWanted, ref openingWeight, step);
            changed |= StepTheme(endCreditsSource, endCreditsClip, endCreditsWanted, ref endCreditsWeight, step);
            if (changed) ApplyMusicMix();
        }

        private bool StepTheme(AudioSource src, AudioClip clip, bool wanted, ref float weight, float step)
        {
            if (src == null || clip == null) return false;
            float before = weight;
            if (wanted)
            {
                if (!src.isPlaying && weight <= 0f)
                {
                    src.clip = clip;
                    src.time = 0f;
                    src.Play();
                    if (musicPaused) src.Pause();
                }
                else if (!src.isPlaying && !musicPaused)
                {
                    // Theme ran to its end while still wanted: loop it.
                    src.Play();
                }
                weight = Mathf.MoveTowards(weight, 1f, step);
            }
            else
            {
                weight = Mathf.MoveTowards(weight, 0f, step);
                if (weight <= 0f && src.isPlaying) src.Stop();
            }
            return !Mathf.Approximately(before, weight);
        }

        /// <summary>Master music volume 0–1 (persisted). Applies immediately.</summary>
        public void SetMusicVolume(float volume01)
        {
            targetVolume = Mathf.Clamp01(volume01);
            PlayerPrefs.SetFloat(PrefMusic, targetVolume);
            PlayerPrefs.Save();
            ApplyMusicVolumeImmediate(targetVolume);
        }

        /// <summary>Master SFX volume 0–1 (persisted).</summary>
        public void SetSfxVolume(float volume01)
        {
            sfxVolume = Mathf.Clamp01(volume01);
            PlayerPrefs.SetFloat(PrefSfx, sfxVolume);
            PlayerPrefs.Save();
            EnsureSfxReady();
            if (soundEffectSource != null) soundEffectSource.volume = sfxVolume;
        }

        private void ApplyMusicVolumeImmediate(float volume)
        {
            if (fadeCoroutine != null)
            {
                StopCoroutine(fadeCoroutine);
                fadeCoroutine = null;
            }
            masterLevel = volume;
            ApplyMusicMix();
        }

        private void EnsureSfxClips()
        {
            if (hexHoverClip == null) hexHoverClip = CreateHexHoverClip();
            if (tileSnapClip == null) tileSnapClip = CreateTileSnapClip();
            if (placeClickClip == null) placeClickClip = CreatePlaceClickClip();
        }

        private void EnsureSfxReady()
        {
            if (soundEffectSource == null || hexHoverClip == null || tileSnapClip == null || placeClickClip == null)
                SetupAudio();
            else
                EnsureSfxClips();
        }

        /// <summary>
        /// Transitions the background music volume smoothly to a target level.
        /// </summary>
        public void FadeTo(float volume, float duration)
        {
            targetVolume = Mathf.Clamp01(volume);
            if (fadeCoroutine != null)
            {
                StopCoroutine(fadeCoroutine);
            }
            if (duration <= 0.01f || musicSource == null)
            {
                ApplyMusicVolumeImmediate(targetVolume);
                return;
            }
            fadeCoroutine = StartCoroutine(FadeVolumeCoroutine(targetVolume, duration));
        }

        private IEnumerator FadeVolumeCoroutine(float target, float duration)
        {
            float startVolume = masterLevel;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                masterLevel = Mathf.Lerp(startVolume, target, elapsed / duration);
                ApplyMusicMix();
                yield return null;
            }

            masterLevel = target;
            ApplyMusicMix();
            fadeCoroutine = null;
        }

        /// <summary>
        /// Pause background music.
        /// </summary>
        public void PauseMusic()
        {
            musicPaused = true;
            foreach (var src in new[] { musicSource, crisisSource, dustStormSource, openingSource, endCreditsSource })
                if (src != null && src.isPlaying) src.Pause();
        }

        /// <summary>
        /// Resume background music.
        /// </summary>
        public void ResumeMusic()
        {
            musicPaused = false;
            for (int i = 0; i < 3; i++)
            {
                var src = SourceFor((MusicMood)i);
                if (src != null && !src.isPlaying && (moodWeights[i] > 0f || i == (int)currentMood)) src.UnPause();
            }
            if (openingSource != null && !openingSource.isPlaying && openingWeight > 0f && openingSource.clip != null) openingSource.UnPause();
            if (endCreditsSource != null && !endCreditsSource.isPlaying && endCreditsWeight > 0f && endCreditsSource.clip != null) endCreditsSource.UnPause();
        }

        public void PlayHexHoverSound()
        {
            PlaySfx(hexHoverClip, 0.7f);
        }

        /// <summary>Soft tick when the tile ghost snaps to a new cell.</summary>
        public void PlayTileSnapSound(bool joining = false)
        {
            PlaySfx(tileSnapClip, joining ? 1.1f : 0.75f);
        }

        /// <summary>Click when the player confirms a card tile placement.</summary>
        public void PlayPlaceClickSound()
        {
            PlaySfx(placeClickClip, 1.2f);
        }

        /// <summary>Play a one-shot at the current SFX master volume (0 = muted).</summary>
        public void PlaySfxClip(AudioClip clip, float volumeScale = 1f)
        {
            PlaySfx(clip, volumeScale);
        }

        private void PlaySfx(AudioClip clip, float volumeScale = 1f)
        {
            EnsureSfxReady();
            if (soundEffectSource == null || clip == null) return;
            soundEffectSource.PlayOneShot(clip, volumeScale);
        }

        private static AudioClip CreateHexHoverClip()
        {
            const int sampleRate = 44100;
            const float duration = 0.08f;
            int sampleCount = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[sampleCount];

            for (int sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
            {
                float time = sampleIndex / (float)sampleRate;
                float envelope = Mathf.Exp(-time * 28f);
                samples[sampleIndex] = (Mathf.Sin(2f * Mathf.PI * 880f * time) +
                    0.35f * Mathf.Sin(2f * Mathf.PI * 1320f * time)) * envelope * 0.35f;
            }

            AudioClip clip = AudioClip.Create("HexHover", sampleCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateTileSnapClip()
        {
            const int sampleRate = 44100;
            const float duration = 0.07f;
            int sampleCount = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float time = i / (float)sampleRate;
                float envelope = Mathf.Exp(-time * 36f);
                samples[i] = (Mathf.Sin(2f * Mathf.PI * 620f * time) +
                    0.45f * Mathf.Sin(2f * Mathf.PI * 930f * time)) * envelope * 0.45f;
            }

            AudioClip clip = AudioClip.Create("TileSnap", sampleCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreatePlaceClickClip()
        {
            const int sampleRate = 44100;
            const float duration = 0.1f;
            int sampleCount = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float time = i / (float)sampleRate;
                float clickEnv = Mathf.Exp(-time * 48f);
                float bodyEnv = Mathf.Exp(-time * 16f);
                float click = Mathf.Sin(2f * Mathf.PI * 1600f * time) * clickEnv;
                float body = Mathf.Sin(2f * Mathf.PI * 240f * time) * bodyEnv * 0.6f;
                samples[i] = (click + body) * 0.5f;
            }

            AudioClip clip = AudioClip.Create("PlaceClick", sampleCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
