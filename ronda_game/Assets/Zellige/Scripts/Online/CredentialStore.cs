using System;
using UnityEngine;

namespace Zellige.Online
{
    /// <summary>The guest identity returned by /api/v1/guest. The token is a secret: never log it.</summary>
    [Serializable]
    public sealed class GuestCredential
    {
        public string guestId;
        public string token;
        public long expiresAt;   // epoch seconds
    }

    public interface ICredentialStore
    {
        GuestCredential Load();
        void Save(GuestCredential credential);
        void Clear();
    }

    /// <summary>
    /// PlayerPrefs storage, one entry per server. Accepted by the contract for development and
    /// closed tests only; production storage (Android Keystore) is still an open decision (D12).
    /// </summary>
    public sealed class PlayerPrefsCredentialStore : ICredentialStore
    {
        private readonly string key;

        public PlayerPrefsCredentialStore(string serverUrl)
        {
            key = "zellige.online.guest." + serverUrl;
        }

        public GuestCredential Load()
        {
            string json = PlayerPrefs.GetString(key, "");
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                var credential = JsonUtility.FromJson<GuestCredential>(json);
                return credential != null && !string.IsNullOrEmpty(credential.token) ? credential : null;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        public void Save(GuestCredential credential)
        {
            PlayerPrefs.SetString(key, JsonUtility.ToJson(credential));
            PlayerPrefs.Save();
        }

        public void Clear()
        {
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }
    }
}
