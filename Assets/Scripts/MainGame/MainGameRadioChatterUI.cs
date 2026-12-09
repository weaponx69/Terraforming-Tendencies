using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Radio driver. The general COMMS subtitle box stays removed (owner: audio is enough), but colonist nags
    /// (t295u: processor unpowered, low air, low food) show their line briefly in the HUD corner note, so players
    /// without sound still get it. Calls <see cref="MainGameRadioChatter.Tick"/> so voice clips play, and asks
    /// <see cref="MainGameColonistVoice.Poll"/> about once a second of real time.
    /// </summary>
    public class MainGameRadioChatterUI : MonoBehaviour
    {
        /// <summary>No on-screen box — HUD no longer reserves space above the hint bar.</summary>
        public const float ReservedHeight = 0f;

        static MainGameRadioChatterUI instance;
        float nextPoll;

        public static void Ensure(Transform hudRoot)
        {
            if (hudRoot == null) return;
            if (instance != null)
            {
                if (instance.transform.parent != hudRoot)
                    instance.transform.SetParent(hudRoot, false);
                return;
            }
            var go = new GameObject("Radio Chatter Audio", typeof(RectTransform));
            go.transform.SetParent(hudRoot, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
            rt.sizeDelta = Vector2.zero;
            instance = go.AddComponent<MainGameRadioChatterUI>();
        }

        void Update()
        {
            if (!MainGameRadioChatter.Enabled || !MainGameController.IsActive) return;
            var ctrl = MainGameController.Instance;
            if (ctrl != null && ctrl.Colony != null && Time.unscaledTime >= nextPoll)
            {
                nextPoll = Time.unscaledTime + MainGameColonistVoice.PollSeconds;
                MainGameColonistVoice.Poll(ctrl.Colony);
            }
            var line = MainGameRadioChatter.Tick();
            if (line != null && line.Nag)
                GameDevTV.RTS.UI.MainGameHUD.Instance?.PrependNote(line.Display);
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }
    }
}
