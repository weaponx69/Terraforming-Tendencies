using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace GameDevTV.RTS.UI
{
    /// <summary>
    /// Keeps the menus clickable. Every menu, the pause menu and the card hand depend on one EventSystem with an
    /// Input System UI module. Several scripts used to create their own, and a scene reload (Continue, Main Menu,
    /// Restart) destroys it, so one bad start left every button dead with no error. This checks once a second, puts the
    /// right module back, and says loudly when the Input System itself has no mouse (the other way the menus go dead).
    /// </summary>
    public sealed class UiInputWatchdog : MonoBehaviour
    {
        static UiInputWatchdog instance;
        float nextCheck;
        int noMouseChecks;
        bool warnedModule;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Application.isPlaying || instance != null) return;
            var go = new GameObject("UiInputWatchdog");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<UiInputWatchdog>();
        }

        void Update()
        {
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 1f;

            var systems = FindObjectsByType<EventSystem>(FindObjectsInactive.Include);
            EventSystem es = systems.Length > 0 ? systems[0] : null;
            bool healthy = es != null && es.enabled && es.gameObject.activeInHierarchy
                && es.GetComponent<InputSystemUIInputModule>() != null
                && es.GetComponent<StandaloneInputModule>() == null;
            if (!healthy)
            {
                if (!warnedModule)
                {
                    warnedModule = true;
                    Debug.LogWarning("[UiInputWatchdog] EventSystem missing or on the wrong input module; repairing so the menus stay clickable.");
                }
                if (es != null)
                {
                    es.gameObject.SetActive(true);
                    es.enabled = true;
                }
                UiPlaythroughUtil.EnsureEventSystem();
            }
            else
            {
                warnedModule = false;
            }

            if (Mouse.current == null && Application.isFocused)
            {
                noMouseChecks++;
                if (noMouseChecks == 3)
                    Debug.LogError("[UiInputWatchdog] The Input System has no mouse device, so menu clicks and camera input will not work. In the Editor this means its settings object was lost: stop Play and let scripts reload (or restart Unity). Settings asset: Assets/Settings/InputSystem.inputsettings.asset.");
            }
            else
            {
                noMouseChecks = 0;
            }
        }
    }
}
