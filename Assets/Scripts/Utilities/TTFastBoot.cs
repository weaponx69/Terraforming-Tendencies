using System;
using System.Collections;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GameDevTV.RTS.Utilities
{
    /// <summary>
    /// WebGL fast boot (PK high-priority item, 2026-12-13). In the web build the former Resources assets live in Addressables
    /// bundles. This override answers Resources.Load / LoadAll from those preloaded bundles first, so game code keeps calling
    /// Resources.Load unchanged. In the editor and desktop builds the map is empty and everything falls through to Unity.
    /// </summary>
    public class TTResourcesOverride : ResourcesAPI
    {
        static readonly Dictionary<string, List<Object>> map = new(StringComparer.OrdinalIgnoreCase);
        public static int Count => map.Count;

        static string Norm(string p) => (p ?? "").Replace('\\', '/').Trim('/');

        public static void Add(string key, Object o)
        {
            if (o == null || string.IsNullOrEmpty(key)) return;
            key = Norm(key);
            if (!map.TryGetValue(key, out var list)) map[key] = list = new List<Object>();
            if (!list.Contains(o)) list.Add(o);
        }

        protected override Object Load(string path, Type systemTypeInstance)
        {
            if (map.Count > 0 && map.TryGetValue(Norm(path), out var list))
                foreach (var o in list)
                    if (o != null && (systemTypeInstance == null || systemTypeInstance.IsInstanceOfType(o))) return o;
            return base.Load(path, systemTypeInstance);
        }

        // Shader.Find only sees shaders in the main player data. Bundle-loaded shaders (and Always Included
        // ones that WebGL still fails to resolve by name) are found by scanning already-loaded Shader objects.
        // Do NOT gate that scan on map.Count — MainGame mesh builders can run before Resources preload finishes.
        static readonly Dictionary<string, Shader> shaderCache = new();
        protected override Shader FindShaderByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            var found = base.FindShaderByName(name);
            if (found != null) return found;
            if (shaderCache.TryGetValue(name, out var cached) && cached != null) return cached;
            Debug.LogWarning("[TT_SHADER_MISS] Shader.Find('" + name + "') not in main data; checking loaded shaders");
            foreach (var sh in Resources.FindObjectsOfTypeAll<Shader>())
            {
                if (sh == null || sh.name != name) continue;
                shaderCache[name] = sh;
                return sh;
            }
#if !UNITY_EDITOR
            // Desktop/standalone players strip shaders that are only referenced through Shader.Find.
            // Returning null made new Material(Shader.Find(...)) throw and aborted MainGame boot
            // (no hex disk, no colonists, no time bar). Hand back the Resources fallback shader instead.
            // Hidden/* shaders are engine/pipeline internals (e.g. URP FallbackLoading); never substitute those.
            var fallback = name.StartsWith("Hidden/", StringComparison.Ordinal) ? null : TTShader.RuntimeFallbackShader();
            if (fallback != null)
            {
                shaderCache[name] = fallback;
                Debug.LogWarning("[TT_SHADER_FALLBACK] Shader.Find('" + name + "') unavailable; using '" + fallback.name + "'");
                return fallback;
            }
#endif
            return null;
        }

        protected override Object[] LoadAll(string path, Type systemTypeInstance)
        {
            var found = base.LoadAll(path, systemTypeInstance);
            if (map.Count == 0) return found;
            string p = Norm(path);
            var all = new List<Object>(found);
            foreach (var kv in map)
            {
                if (p.Length > 0 && !kv.Key.Equals(p, StringComparison.OrdinalIgnoreCase)
                    && !kv.Key.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var o in kv.Value)
                    if (o != null && (systemTypeInstance == null || systemTypeInstance.IsInstanceOfType(o)) && !all.Contains(o)) all.Add(o);
            }
            return all.ToArray();
        }
    }

    /// <summary>
    /// Safe Shader.Find / Material creation for WebGL fast boot. Never calls <c>new Material(null)</c> —
    /// that ArgumentNullException was aborting SyncBoardFromPlanet (Starship missing, shader spam).
    /// </summary>
    public static class TTShader
    {
        static readonly string[] LitChain =
        {
            "Universal Render Pipeline/Lit",
            "Universal Render Pipeline/Simple Lit",
            "Universal Render Pipeline/Unlit",
            "TT/WebGLUnlit",
            "Standard",
            "Unlit/Color",
            "Sprites/Default"
        };

        static readonly string[] UnlitChain =
        {
            "Universal Render Pipeline/Unlit",
            "TT/WebGLUnlit",
            "Unlit/Color",
            "Sprites/Default",
            "Universal Render Pipeline/Lit"
        };

        static Shader runtimeFallback;
        static bool runtimeFallbackLooked;
        /// <summary>Last-resort shader for player builds: TT/WebGLUnlit kept in Resources, else any always-included unlit.</summary>
        internal static Shader RuntimeFallbackShader()
        {
            if (runtimeFallback != null) return runtimeFallback;
            if (runtimeFallbackLooked) return null;
            runtimeFallbackLooked = true;
            runtimeFallback = Resources.Load<Shader>("TT/WebGLUnlit");
            if (runtimeFallback == null)
                foreach (var sh in Resources.FindObjectsOfTypeAll<Shader>())
                    if (sh != null && (sh.name == "TT/WebGLUnlit" || sh.name == "Sprites/Default")) { runtimeFallback = sh; if (sh.name == "TT/WebGLUnlit") break; }
            return runtimeFallback;
        }

        /// <summary>Shader asset kept in Boot Resources (not Addressables) so WebGL fast-boot always has a fallback.</summary>
        static Shader BootFallback()
        {
            var fromRes = Resources.Load<Shader>("TT/WebGLUnlit");
            if (fromRes != null) return fromRes;
            return Shader.Find("TT/WebGLUnlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
        }

        /// <summary>Resolve the first available shader from <paramref name="names"/>, then a hard fallback.</summary>
        public static Shader Resolve(params string[] names)
        {
            if (names != null)
            {
                for (int i = 0; i < names.Length; i++)
                {
                    string n = names[i];
                    if (string.IsNullOrEmpty(n)) continue;
                    var s = Shader.Find(n);
                    if (s != null) return s;
                }
            }
            var last = BootFallback();
            if (last == null)
                Debug.LogError("[TTShader] No shader available (Boot TT/WebGLUnlit missing from Resources).");
            return last;
        }

        public static Shader Lit() => Resolve(LitChain);
        public static Shader Unlit() => Resolve(UnlitChain);

        static Material litTemplate;

        /// <summary>
        /// Clone a Resources material that already references URP Lit by GUID so the shader is
        /// pulled into the Boot player. Shader.Find alone often returns null on WebGL fast-boot.
        /// </summary>
        public static Material CreateLit(string materialName = null)
        {
            // WebGL player: package URP Lit is often present but stripped to zero variants, and
            // enableInstancing on that material draws nothing. The Boot Resources shader is compiled
            // into the data file and is the one that actually shows the Starship.
#if UNITY_WEBGL && !UNITY_EDITOR
            // Package Lit is often stripped to nothing in the player. The Boot unlit shader
            // is compiled into the data file. Instancing stays off: the instanced variant is stripped
            // and enableInstancing then drops the draw.
            // The Boot Resources shader is the one compiled into the player with both forward passes.
            // Package Unlit is often present by name and still draws nothing.
            var boot = BootFallback() ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (boot != null)
            {
                var web = new Material(boot) { enableInstancing = false };
                if (!string.IsNullOrEmpty(materialName)) web.name = materialName;
                return web;
            }
#endif
            if (litTemplate == null) litTemplate = Resources.Load<Material>("TT/WebGLLitTemplate");
            Material m;
            if (litTemplate != null && litTemplate.shader != null)
                m = new Material(litTemplate);
            else
            {
                var sh = Lit();
                if (sh == null) return null;
                m = new Material(sh);
            }
            if (!string.IsNullOrEmpty(materialName)) m.name = materialName;
            return m;
        }

        /// <summary>Log which critical shaders resolve after Addressables preload (WebGL diag).</summary>
        public static void LogWarmResults(string tag)
        {
            string[] critical =
            {
                "Universal Render Pipeline/Lit",
                "Universal Render Pipeline/Unlit",
                "Universal Render Pipeline/Simple Lit",
                "Universal Render Pipeline/Terrain/Lit",
                "Standard",
                "Sprites/Default",
                "Hidden/TT/ClimateSkybox",
                "Hidden/Internal-Colored"
            };
            var sb = new System.Text.StringBuilder("[TTShader] Warm ").Append(tag).Append(':');
            for (int i = 0; i < critical.Length; i++)
            {
                var s = Shader.Find(critical[i]);
                sb.Append(' ').Append(critical[i]).Append('=').Append(s != null ? "OK" : "MISS");
            }
            Debug.Log(sb.ToString());
        }
    }

    /// <summary>
    /// Boot flow for the web build: the light Boot scene shows the title menu right away and preloads the gameplay bundles in the
    /// background; New Game / Continue loads the Addressable MainGame scene behind a navy progress bar. Without Addressables
    /// content (editor, desktop builds) it loads the MainGame scene from the build list instead.
    /// </summary>
    public static class TTFastBoot
    {
        public const string GameplayKey = "MainGame";
        public const string ResLabel = "tt-res";
        public const string SpriteLabel = "tt-sprite";

        public const string BootSceneName = "Boot";

        /// <summary>True while the light Boot title scene is active (web fast boot). Game startup helpers skip themselves there.</summary>
        public static bool InBootScene => SceneManager.GetActiveScene().name == BootSceneName;

        static bool preloadStarted, preloadDone, addressableScene;
        static float preloadProgress;
        static TTFastBootRunner runner;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Install()
        {
            if (!(ResourcesAPI.overrideAPI is TTResourcesOverride)) ResourcesAPI.overrideAPI = new TTResourcesOverride();
        }

        static TTFastBootRunner Runner
        {
            get
            {
                if (runner == null)
                {
                    var go = new GameObject("TT Fast Boot");
                    Object.DontDestroyOnLoad(go);
                    runner = go.AddComponent<TTFastBootRunner>();
                }
                return runner;
            }
        }

        public static void StartPreload()
        {
            if (!preloadStarted) Runner.StartCoroutine(Preload());
        }

        static IEnumerator Preload()
        {
            if (preloadStarted) { while (!preloadDone) yield return null; yield break; }
            preloadStarted = true;
            var init = Addressables.InitializeAsync(false);
            yield return init;
            if (init.Status != AsyncOperationStatus.Succeeded) { preloadDone = true; yield break; }

            var jobs = new List<(string key, AsyncOperationHandle handle)>();
            var seen = new HashSet<string>();
            var resLocs = Addressables.LoadResourceLocationsAsync(ResLabel);
            yield return resLocs;
            if (resLocs.Status == AsyncOperationStatus.Succeeded && resLocs.Result != null)
                foreach (IResourceLocation l in resLocs.Result)
                    if (seen.Add("o|" + l.InternalId)) jobs.Add((l.PrimaryKey, Addressables.LoadAssetAsync<Object>(l)));
            var spriteLocs = Addressables.LoadResourceLocationsAsync(SpriteLabel);
            yield return spriteLocs;
            if (spriteLocs.Status == AsyncOperationStatus.Succeeded && spriteLocs.Result != null)
                foreach (IResourceLocation l in spriteLocs.Result)
                    if (seen.Add("s|" + l.PrimaryKey)) jobs.Add((l.PrimaryKey, Addressables.LoadAssetAsync<Sprite>(l)));

            int done = 0;
            while (done < jobs.Count)
            {
                done = 0;
                float sum = 0f;
                foreach (var j in jobs) { if (j.handle.IsDone) done++; sum += j.handle.PercentComplete; }
                preloadProgress = jobs.Count == 0 ? 1f : sum / jobs.Count;
                if (done < jobs.Count) yield return null;
            }
            int failed = 0;
            foreach (var j in jobs)
            {
                if (j.handle.Status == AsyncOperationStatus.Succeeded) TTResourcesOverride.Add(j.key, j.handle.Result as Object);
                else failed++;
            }
            if (jobs.Count > 0) Debug.Log($"[TTFastBoot] Preloaded {jobs.Count - failed}/{jobs.Count} bundled assets ({TTResourcesOverride.Count} paths).");
            if (failed > 0) Debug.LogWarning($"[TTFastBoot] {failed} bundled assets failed to load.");
            TTShader.LogWarmResults("after-preload");
            preloadProgress = 1f;
            preloadDone = true;
        }

        /// <summary>From the Boot scene menu: show the progress bar, finish the preload, load MainGame, then run afterLoad.</summary>
        public static void EnterGameplay(string sceneName, Action afterLoad)
        {
            Runner.StartCoroutine(EnterRoutine(string.IsNullOrEmpty(sceneName) ? GameplayKey : sceneName, afterLoad));
        }

        static IEnumerator EnterRoutine(string sceneName, Action afterLoad)
        {
            Runner.Show(true);
            Runner.Set(0f, "LOADING MARS");
            StartPreload();
            while (!preloadDone) { Runner.Set(preloadProgress * 0.75f, "LOADING MARS"); yield return null; }

            bool viaAddressables = false;
            var locs = Addressables.LoadResourceLocationsAsync(sceneName);
            yield return locs;
            viaAddressables = locs.Status == AsyncOperationStatus.Succeeded && locs.Result != null && locs.Result.Count > 0;
            if (viaAddressables)
            {
                addressableScene = true;
                var h = Addressables.LoadSceneAsync(sceneName, LoadSceneMode.Single);
                while (!h.IsDone) { Runner.Set(0.75f + h.PercentComplete * 0.25f, "LANDING"); yield return null; }
                if (h.Status != AsyncOperationStatus.Succeeded) Debug.LogError("[TTFastBoot] Gameplay scene failed to load: " + h.OperationException);
            }
            else
            {
                var op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
                while (op != null && !op.isDone) { Runner.Set(0.75f + op.progress * 0.25f, "LANDING"); yield return null; }
            }
            Runner.Set(1f, "LANDING");
            yield return null;
            TTShader.LogWarmResults("before-maingame");
            afterLoad?.Invoke();
            Runner.Show(false);
        }

        /// <summary>Reload the current gameplay scene (Main Menu, Continue, Restart). Addressable scenes are not in the build list.</summary>
        public static void ReloadActiveScene()
        {
            if (addressableScene) Addressables.LoadSceneAsync(GameplayKey, LoadSceneMode.Single);
            else SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }
    }

    /// <summary>Coroutine host and the navy loading bar.</summary>
    public class TTFastBootRunner : MonoBehaviour
    {
        GameObject canvasGo;
        RectTransform fill;
        TextMeshProUGUI label;

        public void Show(bool on)
        {
            if (on && canvasGo == null) Build();
            if (canvasGo != null) canvasGo.SetActive(on);
        }

        public void Set(float t, string text)
        {
            if (fill == null) return;
            t = Mathf.Clamp01(t);
            fill.anchorMax = new Vector2(t, 1f);
            if (label != null) label.text = $"{text}  {Mathf.RoundToInt(t * 100f)}%";
        }

        void Build()
        {
            canvasGo = new GameObject("TT Loading Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var c = canvasGo.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = short.MaxValue;
            var s = canvasGo.GetComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1920f, 1080f);
            s.matchWidthOrHeight = 0.5f;

            var bg = Rect("Backdrop", canvasGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            bg.gameObject.AddComponent<Image>().color = new Color(0.03f, 0.06f, 0.14f, 1f);

            var frame = Rect("Bar Frame", bg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(900f, 36f));
            frame.gameObject.AddComponent<Image>().color = new Color(0.10f, 0.18f, 0.36f, 1f);
            var inner = Rect("Bar Inner", frame, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-8f, -8f));
            inner.gameObject.AddComponent<Image>().color = new Color(0.02f, 0.04f, 0.10f, 1f);
            fill = Rect("Bar Fill", inner, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero);
            fill.pivot = new Vector2(0f, 0.5f);
            fill.gameObject.AddComponent<Image>().color = new Color(1f, 0.55f, 0.12f, 1f);

            var lr = Rect("Label", bg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 30f), new Vector2(900f, 60f));
            label = lr.gameObject.AddComponent<TextMeshProUGUI>();
            label.alignment = TextAlignmentOptions.Center;
            label.fontSize = 40f;
            label.fontStyle = FontStyles.Bold | FontStyles.Italic;
            label.color = Color.white;
            label.text = "LOADING MARS";
        }

        static RectTransform Rect(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var r = go.GetComponent<RectTransform>();
            r.anchorMin = aMin; r.anchorMax = aMax; r.anchoredPosition = pos; r.sizeDelta = size;
            return r;
        }
    }

    /// <summary>
    /// Browser wheel (deltaY, positive = scroll down) for the WebGL player.
    /// Unity's <c>Mouse.scroll</c> stays at zero there even when the page receives the event.
    /// </summary>
    public static class TTWebWheel
    {
        public struct Frame
        {
            public int Wheel;
            public int Dx;
            public int Dy;
            public int X;
            public int Y;
            public bool Right;
            public bool RightDown;
            public bool HasPointer;
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void TT_ReadInput(ref int wheel, ref int dx, ref int dy, ref int right, ref int x, ref int y, ref int ok);
        static int frame = -1;
        static Frame current;
        static bool prevRight;

        /// <summary>Browser wheel, pointer and right-mouse for this frame. One read, shared by zoom, clicks and look.</summary>
        public static Frame Read()
        {
            if (frame == Time.frameCount) return current;
            frame = Time.frameCount;
            int wheel = 0, dx = 0, dy = 0, right = 0, x = 0, y = 0, ok = 0;
            TT_ReadInput(ref wheel, ref dx, ref dy, ref right, ref x, ref y, ref ok);
            bool held = right != 0;
            current = new Frame
            {
                Wheel = wheel,
                Dx = dx,
                Dy = dy,
                X = x,
                Y = y,
                Right = held,
                RightDown = held && !prevRight,
                HasPointer = ok != 0
            };
            prevRight = held;
            return current;
        }

        /// <summary>
        /// Copy the real browser cursor into the Input System mouse. Unity's WebGL position often sticks,
        /// so clicks, zoom and right-look think the pointer is on the hand when it is on the ground.
        /// </summary>
        public static void ApplyPointer()
        {
            var f = Read();
            if (!f.HasPointer || Mouse.current == null) return;
            Vector2 have = Mouse.current.position.ReadValue();
            var want = new Vector2(f.X, f.Y);
            // Leave a cursor Unity is already tracking alone, so mouse.delta (middle-drag) stays intact.
            if ((want - have).sqrMagnitude < 9f) return;
            UnityEngine.InputSystem.LowLevel.InputState.Change(Mouse.current.position, want);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void BootPointerSync()
        {
            var go = new GameObject("TTWebPointerSync");
            go.hideFlags = HideFlags.HideAndDontSave;
            Object.DontDestroyOnLoad(go);
            go.AddComponent<PointerSync>();
        }

        [DefaultExecutionOrder(-500)]
        sealed class PointerSync : MonoBehaviour
        {
            void Update() => ApplyPointer();
        }
#else
        public static Frame Read() => default;
        public static void ApplyPointer() { }
#endif

        /// <summary>Wheel deltaY since last frame (positive = scroll down).</summary>
        public static int TakeNotches() => Read().Wheel;
    }
}
