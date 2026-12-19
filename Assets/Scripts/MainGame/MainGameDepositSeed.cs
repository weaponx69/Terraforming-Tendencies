using UnityEngine;
using UnityEngine.SceneManagement;

namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Full save and load, phase 2 (PK item 16). Deposit and "?" placement used the shared Unity random stream, so a
    /// reloaded scene put deposits somewhere else and a restored mine could not find its deposit. Placement now runs on
    /// its own seed: a fresh one for every scene load, or the saved one when Continue reloads the scene for a slot.
    /// The outer random stream is saved and put back, so nothing else changes.
    /// </summary>
    public static class MainGameDepositSeed
    {
        static int sceneHandle = int.MinValue;
        static int seed;

        /// <summary>Continue sets this before reloading the scene so placement matches the save.</summary>
        public static int PendingSeed;

        /// <summary>The seed this scene's deposits were placed with (never 0).</summary>
        public static int Current
        {
            get
            {
                Ensure();
                return seed;
            }
        }

        static void Ensure()
        {
            int handle = SceneManager.GetActiveScene().handle;
            if (handle == sceneHandle && seed != 0) return;
            sceneHandle = handle;
            if (PendingSeed != 0)
            {
                seed = PendingSeed;
                PendingSeed = 0;
            }
            else
            {
                seed = System.Environment.TickCount ^ (int)(System.DateTime.Now.Ticks & 0x7FFFFFFF);
                if (seed == 0) seed = 1;
            }
        }

        /// <summary>Switch the Unity random stream to the deposit seed (plus a salt per caller). Pass the result to Pop.</summary>
        public static Random.State Push(int salt)
        {
            var outer = Random.state;
            Random.InitState(Current ^ salt);
            return outer;
        }

        public static void Pop(Random.State outer) => Random.state = outer;
    }
}
