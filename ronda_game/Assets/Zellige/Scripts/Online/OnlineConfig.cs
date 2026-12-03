using System;
using System.IO;
using UnityEngine;

namespace Zellige.Online
{
    /// <summary>
    /// Where the online mode connects. The default ships in Resources/ZelligeOnline/config.json.
    /// In the Editor and in development builds only, persistentDataPath/online-override.json may
    /// replace it (and switch on test auto-play); a release build never reads that file.
    /// </summary>
    [Serializable]
    public sealed class OnlineConfig
    {
        public const string OverrideFileName = "online-override.json";

        public string serverUrl;
        /// <summary>Testing only: plays the first option the server offers. Never set in a release build.</summary>
        public bool autoPlay;

        public static OnlineConfig Load()
        {
            var asset = Resources.Load<TextAsset>("ZelligeOnline/config");
            var config = asset != null ? JsonUtility.FromJson<OnlineConfig>(asset.text) : new OnlineConfig();
            config.autoPlay = false;
            if (Debug.isDebugBuild || Application.isEditor)
            {
                string path = Path.Combine(Application.persistentDataPath, OverrideFileName);
                if (File.Exists(path)) JsonUtility.FromJsonOverwrite(File.ReadAllText(path), config);
            }
            config.serverUrl = (config.serverUrl ?? "").TrimEnd('/');
            return config;
        }
    }
}
