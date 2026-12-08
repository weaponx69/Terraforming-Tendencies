using UnityEngine;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Audio-only radio driver. COMMS subtitle box removed (owner: audio is enough).
    /// Still calls <see cref="MainGameRadioChatter.Tick"/> so voice clips play.
    /// </summary>
    public class MainGameRadioChatterUI : MonoBehaviour
    {
        /// <summary>No on-screen box — HUD no longer reserves space above the hint bar.</summary>
        public const float ReservedHeight = 0f;

        static MainGameRadioChatterUI instance;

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
            MainGameRadioChatter.Tick();
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }
    }
}
