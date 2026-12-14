using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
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

        // Shader.Find only sees shaders in the main build; the ones that came with the bundles are found among loaded shaders.
        static readonly Dictionary<string, Shader> shaderCache = new();
        protected override Shader FindShaderByName(string name)
        {
            var found = base.FindShaderByName(name);
            if (found == null) Debug.LogWarning("[TT_SHADER_MISS] Shader.Find('" + name + "') not in main data; checking loaded shaders");
            if (found != null || map.Count == 0 || string.IsNullOrEmpty(name)) return found;
            if (shaderCache.TryGetValue(name, out var cached) && cached != null) return cached;
            foreach (var sh in Resources.FindObjectsOfTypeAll<Shader>())
                if (sh != null && sh.name == name) { shaderCache[name] = sh; return sh; }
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
}
