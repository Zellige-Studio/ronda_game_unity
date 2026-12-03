using UnityEngine;
using UnityEngine.SceneManagement;
using Zellige.App;
using Zellige.Online;

namespace Zellige.Game
{
    /// <summary>
    /// Chooses who runs Game.unity. When it is loaded for a started online match, the offline
    /// <see cref="GameController"/> is switched off before its Start and an
    /// <see cref="OnlineGameController"/> takes its place. Otherwise nothing happens, so offline
    /// play is exactly as before.
    /// </summary>
    internal static class OnlineBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Hook()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            OnlineSession session = OnlineService.Current;
            if (scene.name != SceneNavigator.GameScene || session == null || !session.MatchStarted) return;

            var offline = Object.FindObjectOfType<GameController>();
            if (offline != null) offline.enabled = false;
            new GameObject("Online Match", typeof(OnlineGameController));
        }
    }
}
