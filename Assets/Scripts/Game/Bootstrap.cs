using UnityEngine;

namespace ShatteredRealms.Game
{
    /// <summary>
    /// Starts the prototype in whatever scene is open, so pressing Play works with no scene setup.
    /// </summary>
    public static class Bootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Start()
        {
            if (Object.FindFirstObjectByType<GameController>() != null) return;
            Screen.orientation = ScreenOrientation.Portrait;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            var go = new GameObject("Shattered Realms");
            go.AddComponent<GameController>();
        }
    }
}
