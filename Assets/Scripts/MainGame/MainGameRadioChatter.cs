using System;
using System.Collections.Generic;
using GameDevTV.RTS.Audio;
using GameDevTV.RTS.Units;
using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// HGW-40 (PK item 34, Brian t108u / t112u): RTS-style radio chatter. Presentation only.
    /// Queues short crew callouts, throttles them, and plays a spoken radio clip (Piper voice + squelch) with the text as subtitles.
    /// </summary>
    public static class MainGameRadioChatter
    {
        public enum Priority { Flavor = 0, Info = 1, Warning = 2 }

        public sealed class Line
        {
            public string Name;
            public string Role;
            public string Text;
            public Priority Prio;
            public string Key;
            /// <summary>HGW-40 / t123u: Resources/Audio/Comms/{VoiceId}__{slot} clip. Subtitles still use Text.</summary>
            public string VoiceId;
            /// <summary>t295u: a colonist nag (processor unpowered, low air, low food). Shown as a brief subtitle and dropped while paused.</summary>
            public bool Nag;
            public string Display => $"[{Name}, {Role}]: {Text}";
        }

        public const float MinGapSeconds = 2f;
        public const float DuplicateWindowSeconds = 10f;
        const string PrefEnabled = "tt_radio_chatter";
        const float BlipVolume = 0.28f;
        const float VoiceVolume = 0.9f;
        const float VoiceTailGap = 0.25f;
        public const string VoiceResourceFolder = "Audio/Comms/";

        static readonly string[] VoiceSlots =
        {
            "lessac", "amy", "kristin", "ryan", "joe", "hfc_male"
        };

        static readonly Dictionary<string, string> KnownVoices = new()
        {
            { "Mara Voss", "lessac" },
            { "Lena Petrova", "kristin" },
            { "Priya Nair", "lessac" },
            { "Sofia Lindqvist", "kristin" },
            { "Hana Kim", "amy" },
            { "Iris Moreau", "lessac" },
            { "Nadia Kowalski", "kristin" },
            { "Yuki Tanaka", "amy" },
            { "Ava Reyes", "amy" },
            { "Kenji Sato", "ryan" },
            { "Tomas Okafor", "joe" },
            { "Ruiz Delgado", "hfc_male" },
            { "Jonah Becker", "ryan" },
            { "Malik Haddad", "joe" },
            { "Owen Brandt", "hfc_male" },
            { "Dev Patel", "ryan" },
            { "Leo Santos", "joe" },
            { "Ben Adeyemi", "hfc_male" },
            { "CAPCOM", "alan" },
        };

        public static Func<float> Now = () => Time.unscaledTime;

        // t295u: colonist nags. Real-time cooldowns per issue (unscaled, so 10x..100,000x never speeds them up).
        public const float NagProcessorCooldown = 60f;
        public const float NagProcessorUrgentCooldown = 45f;
        public const float NagAirCooldown = 75f;
        public const float NagFoodCooldown = 90f;
        /// <summary>No two nag lines closer than this, whatever the issue, so three problems do not chatter back to back.</summary>
        public const float NagGlobalGapSeconds = 15f;

        /// <summary>True while the game clock is paused. Tests replace it.</summary>
        public static Func<bool> IsPaused = () =>
        {
            var tl = MainGameTimeLapse.Instance;
            return tl != null && tl.IsPaused;
        };

        static readonly Dictionary<string, float> nagLast = new();
        static float lastNagAt = -1000f;

        static readonly List<Line> queue = new();
        static readonly Dictionary<string, float> recent = new();
        static readonly Dictionary<string, int> linePick = new();
        static float lastShownAt = -1000f;
        static float nextFreeAt = -1000f;
        static AudioClip squelch;
        static AudioSource voiceSource;
        // Next-sprint backlog (Brian t419u): Apollo Quindar tones. 2525 Hz key-down beep before every crew
        // transmission and 2475 Hz key-up beep after it, scheduled on the DSP clock so speech is never clipped.
        static AudioSource quindarInSource, quindarOutSource;
        static AudioClip quindarIntro, quindarOutro;
        public const float QuindarIntroHz = 2525f;
        public const float QuindarOutroHz = 2475f;
        public const float QuindarSeconds = 0.2f;
        public const float QuindarFadeSeconds = 0.01f;
        /// <summary>Beep level relative to the voice (clip peak is 0.5), so it reads as radio, not a piercing alarm.</summary>
        public const float QuindarLevel = 0.34f;
        const float QuindarLead = 0.04f;
        const float QuindarGapIn = 0.06f;
        const float QuindarGapOut = 0.05f;
        static int enabledCached = -1;
        static float lastComplaintRadio = -1000f;
        static float lastIdleRadio = -1000f;

        public static event Action<Line> LineShown;

        /// <summary>PK item 48: true while an FMV comms briefing plays. The radio holds (no crew/CAPCOM voice over the Mission Director).</summary>
        public static Func<bool> FmvBriefingActive = () => false;
        /// <summary>PK item 48: true when an FMV briefing already says what this radio key says (mara-open, ship-battery-low, dust...). The line is dropped.</summary>
        public static Func<string, bool> FmvCoversKey = _ => false;

        /// <summary>PK item 48: a briefing is starting. Stop any transmission and Quindar mid-air and drop queued duplicates.</summary>
        public static void YieldToFmv()
        {
            StopVoice();
            queue.RemoveAll(l => l != null && FmvCoversKey(l.Key));
        }

        public static bool Enabled
        {
            get
            {
                if (enabledCached < 0)
                    enabledCached = PlayerPrefs.GetInt(PrefEnabled, 1);
                return enabledCached != 0;
            }
            set
            {
                enabledCached = value ? 1 : 0;
                PlayerPrefs.SetInt(PrefEnabled, enabledCached);
                PlayerPrefs.Save();
                if (!value)
                {
                    queue.Clear();
                    StopVoice();
                }
            }
        }

        /// <summary>EditMode tests and screenshot helpers.</summary>
        public static void ResetForTests()
        {
            queue.Clear();
            recent.Clear();
            linePick.Clear();
            lastShownAt = -1000f;
            nextFreeAt = -1000f;
            lastComplaintRadio = -1000f;
            lastIdleRadio = -1000f;
            nagLast.Clear();
            lastNagAt = -1000f;
            StopVoice();
            LineShown = null;
            Now = () => Time.unscaledTime;
            IsPaused = () =>
            {
                var tl = MainGameTimeLapse.Instance;
                return tl != null && tl.IsPaused;
            };
            enabledCached = 1;
        }

        public static int QueueCount => queue.Count;

        public static void Push(Priority prio, string key, string name, string role, string text, string voiceId = null)
        {
            if (!Enabled) return;
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(key)) return;
            float now = Now();
            if (recent.TryGetValue(key, out float seen) && now - seen < DuplicateWindowSeconds)
                return;
            for (int i = 0; i < queue.Count; i++)
                if (queue[i].Key == key) return;

            recent[key] = now;
            var line = new Line
            {
                Prio = prio,
                Key = key,
                Name = string.IsNullOrEmpty(name) ? "CAPCOM" : name,
                Role = string.IsNullOrEmpty(role) ? "Command" : role,
                Text = text,
                VoiceId = string.IsNullOrEmpty(voiceId) ? BaseVoiceKey(key) + "_0" : voiceId
            };
            if (prio == Priority.Warning)
            {
                int i = 0;
                while (i < queue.Count && queue[i].Prio == Priority.Warning) i++;
                queue.Insert(i, line);
            }
            else queue.Add(line);
        }

        /// <summary>Call once a frame (unscaled). Returns the line that just started, if any.</summary>
        static readonly Dictionary<string, AudioClip> voiceClipCache = new();
        static Line pendingVoiceLine;
        static ResourceRequest pendingVoiceRequest;
        static string pendingVoiceKey;
        static bool pendingVoiceFallbackTried;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetVoiceCache()
        {
            voiceClipCache.Clear();
            pendingVoiceLine = null;
            pendingVoiceRequest = null;
            pendingVoiceKey = null;
            pendingVoiceFallbackTried = false;
        }

        public static Line Tick()
        {
            if (!Enabled) return null;
            // PK item 48: hold the radio while an FMV briefing talks; drop lines the briefing already covers.
            if (FmvBriefingActive()) { pendingVoiceLine = null; pendingVoiceRequest = null; StopVoice(); return null; }

            // Finish any async voice clip load started on a previous frame (avoids 100ms main-thread FMOD decode stalls).
            if (pendingVoiceLine != null && pendingVoiceRequest != null)
            {
                if (!pendingVoiceRequest.isDone) return null;
                var loaded = pendingVoiceRequest.asset as AudioClip;
                if (loaded == null && !pendingVoiceFallbackTried)
                {
                    string slot = VoiceSlotFor(pendingVoiceLine.Name);
                    if (slot != "alan")
                    {
                        pendingVoiceFallbackTried = true;
                        pendingVoiceKey = ClipResourcePath(pendingVoiceLine.VoiceId, "alan");
                        if (voiceClipCache.TryGetValue(pendingVoiceKey, out var fbCached))
                        {
                            loaded = fbCached;
                        }
                        else
                        {
                            pendingVoiceRequest = Resources.LoadAsync<AudioClip>(pendingVoiceKey);
                            return null;
                        }
                    }
                }
                if (pendingVoiceKey != null)
                    voiceClipCache[pendingVoiceKey] = loaded;
                var readyLine = pendingVoiceLine;
                pendingVoiceLine = null;
                pendingVoiceRequest = null;
                pendingVoiceKey = null;
                pendingVoiceFallbackTried = false;
                if (readyLine.Nag && IsPaused()) return null;
                lastShownAt = Now();
                float heldAsync = PlayVoiceClip(loaded);
                nextFreeAt = lastShownAt + Mathf.Max(MinGapSeconds, heldAsync + VoiceTailGap);
                LineShown?.Invoke(readyLine);
                return readyLine;
            }

            if (queue.Count == 0) return null;
            queue.RemoveAll(l => l != null && FmvCoversKey(l.Key));
            if (queue.Count == 0) return null;
            // t295u: a nag never speaks while the clock is paused; one that is still queued when the player pauses is dropped.
            if (queue.Exists(l => l.Nag) && IsPaused())
            {
                queue.RemoveAll(l => l.Nag);
                if (queue.Count == 0) return null;
            }
            if (Now() < nextFreeAt) return null;
            if (Now() - lastShownAt < MinGapSeconds) return null;
            var line = queue[0];
            queue.RemoveAt(0);

            // Kick off async Resources.LoadAsync if the voice clip is not cached yet.
            if (Application.isPlaying && !string.IsNullOrEmpty(line.VoiceId))
            {
                string slot = VoiceSlotFor(line.Name);
                string key = ClipResourcePath(line.VoiceId, slot);
                if (!voiceClipCache.ContainsKey(key))
                {
                    pendingVoiceLine = line;
                    pendingVoiceKey = key;
                    pendingVoiceFallbackTried = slot == "alan";
                    pendingVoiceRequest = Resources.LoadAsync<AudioClip>(key);
                    return null;
                }
            }

            lastShownAt = Now();
            float held = PlayVoice(line);
            nextFreeAt = lastShownAt + Mathf.Max(MinGapSeconds, held + VoiceTailGap);
            LineShown?.Invoke(line);
            return line;
        }

        public static void PlayBlip()
        {
            if (!Enabled || !Application.isPlaying) return;
            var audio = AudioManager.Instance;
            if (audio == null || audio.SfxVolume <= 0.001f) return;
            if (squelch == null) squelch = CreateSquelchClip();
            audio.PlaySfxClip(squelch, BlipVolume);
        }

        public static AudioClip CreateSquelchClip()
        {
            const int sampleRate = 44100;
            const float duration = 0.18f;
            int n = Mathf.CeilToInt(sampleRate * duration);
            var samples = new float[n];
            var rng = new System.Random(0x5A7E11);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sampleRate;
                float env = t < 0.012f
                    ? t / 0.012f
                    : Mathf.Exp(-(t - 0.012f) * 22f);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Band-limited hiss plus a brief mid-high "open squelch" tone.
                float tone = Mathf.Sin(2f * Mathf.PI * 2850f * t) * Mathf.Exp(-t * 40f);
                float click = t < 0.018f ? Mathf.Sin(2f * Mathf.PI * 4200f * t) * (1f - t / 0.018f) : 0f;
                samples[i] = (noise * 0.55f + tone * 0.22f + click * 0.35f) * env * 0.45f;
            }
            var clip = AudioClip.Create("RadioSquelch", n, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>Quindar beep: a clean sine with a raised-cosine fade in and out (no click). Peak 0.5.</summary>
        public static AudioClip CreateQuindarClip(string name, float hz, float seconds = QuindarSeconds,
            float fade = QuindarFadeSeconds, int sampleRate = 44100)
        {
            var samples = CreateQuindarSamples(hz, seconds, fade, sampleRate);
            var clip = AudioClip.Create(name, samples.Length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        public static float[] CreateQuindarSamples(float hz, float seconds, float fade, int sampleRate)
        {
            int n = Mathf.Max(2, Mathf.RoundToInt(sampleRate * seconds));
            int f = Mathf.Clamp(Mathf.RoundToInt(sampleRate * fade), 1, n / 2);
            var s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float env = 1f;
                if (i < f) env = 0.5f - 0.5f * Mathf.Cos(Mathf.PI * i / f);
                else if (i >= n - f) env = 0.5f - 0.5f * Mathf.Cos(Mathf.PI * (n - 1 - i) / f);
                s[i] = Mathf.Sin(2f * Mathf.PI * hz * i / sampleRate) * env * 0.5f;
            }
            return s;
        }

        public static string VoiceSlotFor(string name)
        {
            if (string.IsNullOrEmpty(name)) return "alan";
            if (KnownVoices.TryGetValue(name, out string slot)) return slot;
            return VoiceSlots[StableHash(name) % VoiceSlots.Length];
        }

        public static int StableHash(string s)
        {
            unchecked
            {
                int h = 23;
                for (int i = 0; i < s.Length; i++)
                    h = h * 31 + char.ToLowerInvariant(s[i]);
                return h & 0x7fffffff;
            }
        }

        public static string ClipResourcePath(string voiceId, string slot) =>
            VoiceResourceFolder + voiceId + "__" + slot;

        /// <summary>Strip a dynamic building-name suffix so "build-crew-Ice Aquifer" loads build-crew_N.</summary>
        public static string BaseVoiceKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return "line";
            string[] prefixes = { "build-crew-", "build-enroute-", "build-onsite-", "build-done-" };
            for (int i = 0; i < prefixes.Length; i++)
                if (key.StartsWith(prefixes[i], StringComparison.Ordinal))
                    return prefixes[i].TrimEnd('-');
            return key;
        }

        static void StopVoice()
        {
            try
            {
                // Stop() also cancels a PlayScheduled that has not started yet (isPlaying is false then).
                if (voiceSource != null) voiceSource.Stop();
                if (quindarInSource != null) quindarInSource.Stop();
                if (quindarOutSource != null) quindarOutSource.Stop();
            }
            catch { /* edit-mode teardown */ }
        }

        static void EnsureVoiceSource()
        {
            if (voiceSource != null) return;
            var go = new GameObject("RadioVoice");
            if (Application.isPlaying)
                UnityEngine.Object.DontDestroyOnLoad(go);
            else
                go.hideFlags = HideFlags.HideAndDontSave;
            voiceSource = go.AddComponent<AudioSource>();
            voiceSource.playOnAwake = false;
            voiceSource.spatialBlend = 0f;
            voiceSource.ignoreListenerPause = true; // comms tick on unscaled time, including while the clock is paused
            quindarInSource = MakeToneSource(go);
            quindarOutSource = MakeToneSource(go);
        }

        static AudioSource MakeToneSource(GameObject go)
        {
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.ignoreListenerPause = true;
            return s;
        }

        public static AudioClip LoadVoiceClip(Line line)
        {
            if (line == null || string.IsNullOrEmpty(line.VoiceId)) return null;
            string slot = VoiceSlotFor(line.Name);
            string key = ClipResourcePath(line.VoiceId, slot);
            if (voiceClipCache.TryGetValue(key, out var clip) && clip != null)
                return clip;
            if (!voiceClipCache.ContainsKey(key))
            {
                clip = Resources.Load<AudioClip>(key);
                voiceClipCache[key] = clip;
                if (clip != null) return clip;
            }
            if (slot != "alan")
            {
                string fbKey = ClipResourcePath(line.VoiceId, "alan");
                if (voiceClipCache.TryGetValue(fbKey, out var fbClip))
                    return fbClip;
                fbClip = Resources.Load<AudioClip>(fbKey);
                voiceClipCache[fbKey] = fbClip;
                return fbClip;
            }
            return null;
        }

        /// <summary>Play the matching spoken clip (squelch is baked in). Falls back to the old blip. Returns clip length, or 0 if silent.</summary>
        public static float PlayVoice(Line line)
        {
            if (!Enabled) return 0f;
            if (!Application.isPlaying) return 0f; // edit-mode tests: no audio, no DontDestroyOnLoad
            var clip = LoadVoiceClip(line);
            return PlayVoiceClip(clip);
        }

        static float PlayVoiceClip(AudioClip clip)
        {
            if (!Enabled || !Application.isPlaying) return 0f;
            var audio = AudioManager.Instance;
            float vol = audio != null ? audio.SfxVolume * VoiceVolume : VoiceVolume;
            if (vol <= 0.001f) return 0f;
            if (clip != null)
            {
                EnsureVoiceSource();
                StopVoice();
                if (quindarIntro == null) quindarIntro = CreateQuindarClip("QuindarIntro2525", QuindarIntroHz);
                if (quindarOutro == null) quindarOutro = CreateQuindarClip("QuindarOutro2475", QuindarOutroHz);
                voiceSource.volume = vol;
                voiceSource.clip = clip;
                quindarInSource.volume = vol * QuindarLevel;
                quindarOutSource.volume = vol * QuindarLevel;
                quindarInSource.clip = quindarIntro;
                quindarOutSource.clip = quindarOutro;
                // Beep, then the voice, then the key-up beep once the last word is out.
                double t0 = AudioSettings.dspTime + QuindarLead;
                double voiceAt = t0 + quindarIntro.length + QuindarGapIn;
                double outroAt = voiceAt + clip.length + QuindarGapOut;
                quindarInSource.PlayScheduled(t0);
                voiceSource.PlayScheduled(voiceAt);
                quindarOutSource.PlayScheduled(outroAt);
                return (float)(outroAt - t0) + quindarOutro.length + QuindarLead;
            }
            PlayBlip();
            return 0.18f;
        }

        static int NextPick(string key)
        {
            linePick.TryGetValue(key, out int i);
            linePick[key] = i + 1;
            return i;
        }

        static string Pick(string key, params string[] lines)
        {
            if (lines == null || lines.Length == 0) return "";
            int i = NextPick(key);
            return lines[i % lines.Length];
        }

        public static string RoleLabel(MainGameColonist c)
        {
            if (c == null) return "Command";
            if (c.Has(ColonistTrait.Engineer)) return "Engineer";
            if (c.Has(ColonistTrait.Surveyor)) return "Surveyor";
            if (c.Has(ColonistTrait.Scientist)) return "Scientist";
            if (c.Has(ColonistTrait.Grower)) return "Grower";
            if (c.Has(ColonistTrait.Builder)) return "Builder";
            if (c.Has(ColonistTrait.Hauler)) return "Hauler";
            if (c.Has(ColonistTrait.Generalist)) return "Generalist";
            return "Crew";
        }

        static void FromColonist(Priority prio, string key, MainGameColonist who, params string[] lines) =>
            FromColonistVoice(prio, key, who, null, lines);

        static void FromColonistVoice(Priority prio, string key, MainGameColonist who, string voiceBase, params string[] lines)
        {
            if (lines == null || lines.Length == 0) return;
            int i = NextPick(key);
            string text = lines[i % lines.Length];
            string baseKey = string.IsNullOrEmpty(voiceBase) ? BaseVoiceKey(key) : voiceBase;
            string voiceId = baseKey + "_" + (i % lines.Length);
            if (who != null)
                Push(prio, key, who.Name, RoleLabel(who), text, voiceId);
            else
                Push(prio, key, "CAPCOM", "Command", text, voiceId);
        }

        static MainGameColonist First(MainGameColony col, Func<MainGameColonist, bool> pred)
        {
            if (col == null) return null;
            foreach (var c in col.Roster)
                if (c != null && pred(c)) return c;
            return col.Roster.Count > 0 ? col.Roster[0] : null;
        }

        static MainGameColonist Surveyor(MainGameColony col) =>
            First(col, c => c.State == ColonistState.Surveying || c.State == ColonistState.SuitingUp
                || c.Has(ColonistTrait.Surveyor));

        // ── Event hooks (no gameplay changes) ───────────────────────────────

        /// <summary>HGW-412: short spoken Mission Control cue for each of the four intuitive Prologue beats.</summary>
        public static void OnPrologueBeat(string key, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            Push(Priority.Info, key, "Mara Voss", "Mission Control", text, key + "_0");
        }

        public static void OnSurveyDeparted(MainGameColony col)
        {
            var who = Surveyor(col);
            FromColonist(Priority.Info, "survey-depart", who,
                "Survey Team departing on foot. We'll call in when we have a reading.",
                "Copy, Command. Team is stepping off — heading for the marked trail.",
                "Command, this is the survey crew. We're walking out now.");
        }

        public static void OnSurveyArrived(MainGameColony col)
        {
            var who = Surveyor(col) ?? First(col, c => c.Has(ColonistTrait.Surveyor));
            FromColonist(Priority.Info, "survey-arrive", who,
                "Survey Team is back inside. Logs are on your board.",
                "Command, we're home. Trails are in — check the map.",
                "Copy that, we're back at the ship. Briefing in a minute.");
        }

        public static void OnIceFound(MainGameColony col)
        {
            var who = Surveyor(col) ?? First(col, c => c.Has(ColonistTrait.Surveyor));
            FromColonist(Priority.Info, "ice-found", who,
                "Ice confirmed! Marking it on the map.",
                "Command, we've got ice. Planting a marker now.",
                "Copy — ice deposit is real. Sending the grid from here.");
        }

        public static void OnOrbitalScan(MainGameColony col, string kind, int dist, string dir)
        {
            var who = First(col, c => c.Has(ColonistTrait.Scientist));
            string k = string.IsNullOrEmpty(kind) ? "ice" : kind;
            string d = string.IsNullOrEmpty(dir) ? "out" : dir;
            string an = "aeiou".IndexOf(char.ToLowerInvariant(k[0])) >= 0 ? "an" : "a";
            string voice = k == "minerals" ? "orbital-scan-minerals" : k == "ice" ? "orbital-scan-ice" : "orbital-scan";
            FromColonistVoice(Priority.Info, "orbital-scan", who, voice,
                $"Orbital Scan has {an} {k} signal, about {dist} tiles {d} of the ship.",
                $"Command, bird's-eye ping is {an} {k} contact, {dist} tiles {d}. Worth a survey.",
                $"Copy, Scan is painted. {char.ToUpper(k[0]) + k.Substring(1)} bearing {d}, {dist} tiles. Marking it.");
        }

        /// <summary>Ship-interior work (hydro rack fitting): no walk, the crew is on site at once.</summary>
        public static void OnBuildCrewAssigned(IList<MainGameColonist> crew, string buildingName)
        {
            if (crew == null || crew.Count == 0) return;
            var who = crew[0];
            string b = string.IsNullOrEmpty(buildingName) ? "the site" : buildingName;
            FromColonist(Priority.Info, "build-crew-" + b, who,
                $"Crew on site. Starting the {b}.",
                $"Command, this is {who.FirstName}. We're on the {b} and starting work.",
                $"Copy that — {b} crew is assigned and moving.");
        }

        public static void OnBuildCrewEnRoute(IList<MainGameColonist> crew, string buildingName)
        {
            if (crew == null || crew.Count == 0) return;
            var who = crew[0];
            string b = string.IsNullOrEmpty(buildingName) ? "the site" : buildingName;
            FromColonist(Priority.Info, "build-enroute-" + b, who,
                $"Crew en route to the {b}.",
                $"Command, this is {who.FirstName}. Walking out to the {b} now.",
                $"Copy that — {b} crew is on the move.");
        }

        public static void OnBuildCrewOnSite(IList<MainGameColonist> crew, string buildingName)
        {
            if (crew == null || crew.Count == 0) return;
            var who = crew[0];
            string b = string.IsNullOrEmpty(buildingName) ? "the site" : buildingName;
            FromColonist(Priority.Info, "build-onsite-" + b, who,
                $"On site. Starting work on the {b}.",
                $"Command, {who.FirstName}. We're on the {b} and starting work.",
                $"Copy that — {b} crew is on the pad.");
        }

        public static void OnBuildingOnline(string buildingName, MainGameColonist who = null)
        {
            // HGW-205: never announce buildings that are only being restored from a save (no text, no voice).
            if (MainGameSaveSlots.ApplyingSnapshot) return;
            if (string.IsNullOrEmpty(buildingName)) return;
            if (buildingName.IndexOf("Power Cable", StringComparison.OrdinalIgnoreCase) >= 0) return;
            bool hydro = buildingName.IndexOf("Hydroponics", StringComparison.OrdinalIgnoreCase) >= 0;
            if (hydro)
            {
                FromColonist(Priority.Info, "hydro-online", who,
                    "Hydro rack is online. Ready to grow when you assign a Grower.",
                    "Command, the hydroponics rack is up and green.",
                    "Copy — hydro rack is fitted and online.");
                return;
            }
            FromColonist(Priority.Info, "build-done-" + buildingName, who,
                $"{buildingName} is complete and coming online.",
                $"Command, the {buildingName} is built. We're clear of the pad.",
                $"Copy that — {buildingName} is online.");
        }

        public static void OnCableCrewOut(IList<MainGameColonist> crew, string targetName, int tiles)
        {
            var who = crew != null && crew.Count > 0 ? crew[0] : null;
            string t = string.IsNullOrEmpty(targetName) ? "the building" : targetName;
            FromColonist(Priority.Info, "cable-out", who,
                $"Cable crew heading out to the {t}, {tiles} tiles. We'll lay as we go.",
                $"Command, this is the cable crew. Stepping off for the {t}.",
                $"Copy, we're walking the line to the {t}. Spool's with us.");
        }

        public static void OnCableProgress(string targetName, int laid, int total)
        {
            if (laid <= 0 || laid >= total) return;
            string t = string.IsNullOrEmpty(targetName) ? "the building" : targetName;
            FromColonist(Priority.Info, "cable-progress", null,
                $"Cable's down, {laid} of {total} tiles toward the {t}.",
                $"Command, line is at {laid} of {total}. Still walking it in.",
                $"Copy — {laid}/{total} tiles laid. Continuing toward the {t}.");
        }

        public static void OnPowerConnected(string targetName)
        {
            string t = string.IsNullOrEmpty(targetName) ? "the building" : targetName;
            FromColonist(Priority.Info, "power-connected", null,
                $"{t} is connected to power. Line's in.",
                $"Command, the {t} is on the grid. Cable's complete.",
                $"Copy that — power is through to the {t}.");
        }

        /// <summary>
        /// t295u: true when a nag for <paramref name="issue"/> may be queued now (not paused, issue cooldown over,
        /// global gap over). Stamps both clocks when it returns true.
        /// </summary>
        public static bool TryStartNag(string issue, float cooldown)
        {
            if (!Enabled || string.IsNullOrEmpty(issue)) return false;
            if (IsPaused()) return false;
            float now = Now();
            if (nagLast.TryGetValue(issue, out float last) && now - last < cooldown) return false;
            if (now - lastNagAt < NagGlobalGapSeconds) return false;
            for (int i = 0; i < queue.Count; i++)
                if (queue[i].Nag) return false; // one nag waiting is enough
            nagLast[issue] = now;
            lastNagAt = now;
            return true;
        }

        static bool PushNag(string issue, float cooldown, Priority prio, string key, MainGameColonist who, params string[] lines)
        {
            if (!TryStartNag(issue, cooldown)) return false;
            int before = queue.Count;
            FromColonistVoice(prio, key, who, null, lines);
            if (queue.Count == before) return false;
            for (int i = 0; i < queue.Count; i++)
                if (queue[i].Key == key) queue[i].Nag = true;
            return true;
        }

        /// <summary>
        /// t295u (Brian: the colonists should nag that the Atmosphere Processor is not powered). Same condition as the
        /// NO POWER marker. <paramref name="urgent"/> is the CONTRACT AT RISK grace period.
        /// </summary>
        public static bool OnProcessorUnpowered(MainGameColony col, bool urgent)
        {
            var who = First(col, c => c.Has(ColonistTrait.Engineer));
            if (urgent)
                return PushNag("processor-urgent", NagProcessorUrgentCooldown, Priority.Warning, "no-power-urgent", who,
                    "Processor unpowered! Contract at risk!",
                    "Power the processor, or we lose the contract!",
                    "Contract at risk! Get power to the processor!",
                    "Running out of time! Power the processor!");
            return PushNag("processor", NagProcessorCooldown, Priority.Warning, "no-power", who,
                "Command, the processor has no power.",
                "The processor is dark. It needs power.",
                "No power on the processor, Command.",
                "No power, no air. Power the processor.");
        }

        public static bool OnLowAir(MainGameColony col)
        {
            var who = First(col, c => c.Has(ColonistTrait.Engineer));
            return PushNag("air", NagAirCooldown, Priority.Warning, "low-air", who,
                "Air reserves low! We need the processor running.",
                "Command, oxygen is critical. Get the Atmosphere Processor on line.",
                "Copy, we're short on air. Ice and power to the processor, now.");
        }

        public static bool OnLowFood(MainGameColony col)
        {
            var who = First(col, c => c.Has(ColonistTrait.Grower));
            return PushNag("food", NagFoodCooldown, Priority.Warning, "low-food", who,
                "Food stores are low. We'll feel it in a few days if this holds.",
                "Command, rations are getting thin. We need a grow rack or greenhouse.",
                "Copy, kitchen's light. Advise on food production.");
        }

        public static void OnLowWater(MainGameColony col)
        {
            var who = First(col, c => c.Has(ColonistTrait.Engineer) || c.Has(ColonistTrait.Hauler));
            FromColonist(Priority.Warning, "low-water", who,
                "Water is short. We need ice to the aquifers or the tank.",
                "Command, drinking water is low. Check the ice and the recycler.",
                "Copy — water reserves are down. Don't let the processor take the last ice if we can help it.");
        }

        public static void OnDustStormIncoming(MainGameColony col)
        {
            FromColonist(Priority.Warning, "dust-incoming", First(col, _ => true),
                "Dust storm incoming. Button up anything that needs camp power.",
                "Command, the storm wall is on the forecast. Get wind power and reserves ready.",
                "Copy, weather desk says dust is on the way. Secure the site.");
        }

        public static void OnDustStormHere(MainGameColony col)
        {
            FromColonist(Priority.Warning, "dust-here", First(col, _ => true),
                "Dust storm is on the camp. Camp power is dark — watch the air.",
                "Command, we're in the dust now. Anything on camp power just went down.",
                "Copy, storm is here. Stay on wind or cabled power.");
        }

        public static void OnShuttleLanded(MainGameColony col, int count)
        {
            string voice = count == MainGameData.MainGameShuttleSize ? "shuttle-land-6" : "shuttle-land";
            FromColonistVoice(Priority.Info, "shuttle-land", First(col, _ => true), voice,
                $"Shuttle is down. {count} new crew are coming aboard.",
                $"Command, shuttle has landed. {count} on the ramp.",
                $"Copy, welcome party is out. {count} just stepped off the shuttle.");
        }

        public static void OnComplaint(string speaker, string role, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            float now = Now();
            if (now - lastComplaintRadio < 45f) return;
            lastComplaintRadio = now;
            int i = NextPick("complaint");
            Push(Priority.Flavor, "complaint", speaker, role, text, "complaint_" + (i % 3));
        }

        public static void MaybeIdleFlavor(MainGameColony col)
        {
            if (col == null) return;
            float now = Now();
            if (now - lastIdleRadio < 60f) return;
            if (queue.Count > 0) return;
            if ((Now().GetHashCode() & 7) != 0) return; // roughly rare
            var who = First(col, c => c.State == ColonistState.Idle);
            if (who == null) return;
            lastIdleRadio = now;
            FromColonist(Priority.Flavor, "idle-flavor", who,
                "Holding at the ship. Standing by for tasking.",
                "Command, I'm free if you need a hand on a pad.",
                "Copy, idle at camp. Just say the word.");
        }

        public static void OnWeekLog(MainGameColony col, List<string> log)
        {
            if (log == null) return;
            for (int i = 0; i < log.Count; i++)
            {
                string s = log[i];
                if (string.IsNullOrEmpty(s)) continue;
                if (s.IndexOf("AIR CRITICAL", StringComparison.OrdinalIgnoreCase) >= 0)
                    OnLowAir(col);
                else if (s.StartsWith("Rations low", StringComparison.OrdinalIgnoreCase)
                    || s.StartsWith("Food short", StringComparison.OrdinalIgnoreCase)
                    || s.IndexOf("Food runs out", StringComparison.OrdinalIgnoreCase) >= 0
                    || s.IndexOf("Rations run out", StringComparison.OrdinalIgnoreCase) >= 0)
                    OnLowFood(col);
                else if (s.StartsWith("Water short", StringComparison.OrdinalIgnoreCase)
                    || s.StartsWith("Water low", StringComparison.OrdinalIgnoreCase))
                    OnLowWater(col);
                else if (s.IndexOf("colonists landed", StringComparison.OrdinalIgnoreCase) >= 0)
                    OnShuttleLanded(col, MainGameData.MainGameShuttleSize);
                else if (s.StartsWith("Completed Hydroponics", StringComparison.OrdinalIgnoreCase))
                    OnBuildingOnline(s.Replace("Completed ", "").Trim());
            }
            MaybeIdleFlavor(col);
        }

        /// <summary>
        /// Spoken lead that matches Resources/Audio/Comms/mara-open_0__lessac (Piper lessac + radio FX).
        /// Card body stays the longer OpeningSpeech; radio keeps a short find-ice callout.
        /// </summary>
        public const string OpeningRadioSpeech =
            "First: find ice. No ice means no water and no air. Survey Team paints a trail to a yellow mark, then unpause so the search can run.";

        /// <summary>
        /// Mara week / opening report as radio. Opening still shows the FIND ICE card; weeks are audio-only.
        /// Uses a short lead line for the voice queue (OpeningRadioSpeech for mara-open).
        /// </summary>
        public static void OnMaraReport(MainGameWeekBriefing briefing, string key)
        {
            if (string.IsNullOrEmpty(briefing.Speech) && key != "mara-open") return;
            string k = string.IsNullOrEmpty(key) ? "mara-report" : key;
            string lead = k == "mara-open"
                ? OpeningRadioSpeech
                : FirstSentence(briefing.Speech, 140);
            if (string.IsNullOrEmpty(lead)) return;
            var prio = briefing.Tone == MainGameBriefingTone.Crisis
                ? Priority.Warning
                : briefing.Tone == MainGameBriefingTone.Concern ? Priority.Warning : Priority.Info;
            recent.Remove(k);
            for (int i = queue.Count - 1; i >= 0; i--)
                if (queue[i].Key == k) queue.RemoveAt(i);
            Push(prio, k, briefing.Speaker, briefing.Role, lead, BaseVoiceKey(k) + "_0");
        }

        static string FirstSentence(string text, int maxLen)
        {
            if (string.IsNullOrEmpty(text)) return "";
            int cut = text.IndexOfAny(new[] { '.', '!', '?' });
            string s = cut >= 12 && cut < maxLen ? text.Substring(0, cut + 1) : text;
            if (s.Length <= maxLen) return s.Trim();
            return s.Substring(0, maxLen - 1).TrimEnd() + ".";
        }
    }
}
