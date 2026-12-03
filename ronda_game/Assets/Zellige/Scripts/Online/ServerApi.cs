using System;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace Zellige.Online
{
    /// <summary>An /api/v1 failure: the server's error name, or Name == null when there was no answer.</summary>
    public sealed class ApiException : Exception
    {
        public string Name { get; }
        public long Status { get; }
        public bool IsNetwork => Name == null && Status == 0;

        public ApiException(string name, long status, string message) : base(message)
        {
            Name = name;
            Status = status;
        }
    }

    public interface IServerApi
    {
        Task<GuestCredential> CreateGuest();
        Task<GuestCredential> RefreshGuest(string guestToken);
        /// <summary>A fresh single-use join token.</summary>
        Task<string> NewJoinToken(string guestToken);
    }

    /// <summary>The server's identity API (contract §3). Exact-key JSON bodies. Nothing here is logged.</summary>
    public sealed class ServerApi : IServerApi
    {
        [Serializable] private sealed class GuestRequest { public string clientVersion; public string platform; }
        [Serializable] private sealed class SessionResponse { public string joinToken; }
        [Serializable] private sealed class ErrorBody { public string error; }

        private readonly string baseUrl;

        public ServerApi(string baseUrl)
        {
            this.baseUrl = baseUrl.TrimEnd('/');
        }

        public async Task<GuestCredential> CreateGuest()
        {
            var request = new GuestRequest
            {
                clientVersion = ClientVersion(Application.version),
                platform = Application.platform == RuntimePlatform.Android ? "android" : "editor"
            };
            return JsonUtility.FromJson<GuestCredential>(await Post("guest", null, JsonUtility.ToJson(request)));
        }

        public async Task<GuestCredential> RefreshGuest(string guestToken) =>
            JsonUtility.FromJson<GuestCredential>(await Post("guest/refresh", guestToken, "{}"));

        public async Task<string> NewJoinToken(string guestToken) =>
            JsonUtility.FromJson<SessionResponse>(await Post("session", guestToken, "{}")).joinToken;

        /// <summary>The server accepts ^[0-9A-Za-z._+-]{1,32}$.</summary>
        public static string ClientVersion(string version)
        {
            var clean = new StringBuilder();
            foreach (char c in version ?? "")
            {
                bool allowed = (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || c == '.' || c == '_' || c == '+' || c == '-';
                if (allowed && clean.Length < 32) clean.Append(c);
            }
            return clean.Length > 0 ? clean.ToString() : "0";
        }

        private async Task<string> Post(string path, string bearer, string body)
        {
            using (var request = new UnityWebRequest(baseUrl + "/api/v1/" + path, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)) { contentType = "application/json" };
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                if (bearer != null) request.SetRequestHeader("Authorization", "Bearer " + bearer);
                request.timeout = 15;

                var done = new TaskCompletionSource<bool>();
                request.SendWebRequest().completed += _ => done.TrySetResult(true);
                await done.Task;

                if (request.result == UnityWebRequest.Result.ConnectionError)
                {
                    throw new ApiException(null, 0, "no connection for /api/v1/" + path + ": " + request.error);
                }
                string text = request.downloadHandler.text;
                if (request.responseCode >= 200 && request.responseCode < 300) return text;

                string name = null;
                try { name = JsonUtility.FromJson<ErrorBody>(text)?.error; }
                catch (ArgumentException) { }   // not JSON (a proxy's error page)
                throw new ApiException(name, request.responseCode, "/api/v1/" + path + " failed: " + request.responseCode + " " + name);
            }
        }
    }
}
