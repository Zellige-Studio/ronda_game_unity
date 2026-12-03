using UnityEngine;

namespace Zellige.Online
{
    /// <summary>
    /// Owns the one active <see cref="OnlineSession"/> across scene loads and drives its timers.
    /// Nothing here runs until the player chooses an online mode, so offline play never touches it.
    /// </summary>
    public sealed class OnlineService : MonoBehaviour
    {
        private static OnlineService instance;

        public static OnlineSession Current { get; private set; }
        public static OnlineConfig Config { get; private set; }

        /// <summary>Starts a new session (ending any previous one) and begins connecting.</summary>
        public static OnlineSession StartSession(string displayName)
        {
            EndSession();
            Config = OnlineConfig.Load();
            var identity = new GuestIdentity(new ServerApi(Config.serverUrl), new PlayerPrefsCredentialStore(Config.serverUrl));
            Current = new OnlineSession(identity, new ColyseusMatchmaker(Config.serverUrl), displayName);
            EnsureRunner();
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            _ = Current.Connect();
            return Current;
        }

        public static void EndSession()
        {
            if (Current == null) return;
            Current.Leave();
            Current = null;
            Screen.sleepTimeout = SleepTimeout.SystemSetting;
        }

        private static void EnsureRunner()
        {
            if (instance != null) return;
            var go = new GameObject("Zellige Online");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<OnlineService>();
        }

        private void Update() => Current?.Tick(Time.realtimeSinceStartup);

        private void OnApplicationQuit() => EndSession();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            Current = null;
            Config = null;
        }
    }
}
