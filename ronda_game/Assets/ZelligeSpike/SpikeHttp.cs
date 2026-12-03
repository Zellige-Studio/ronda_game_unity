using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace Zellige.Spike
{
    /// <summary>The raw outcome of one /api/v1 call.</summary>
    public sealed class ApiResult
    {
        public long status;
        public string body;
        public string error;           // the "error" field of an error body, if any
        public bool ok => status >= 200 && status < 300;
    }

    [Serializable] public sealed class GuestCredential { public string guestId; public string token; public long expiresAt; }
    [Serializable] internal sealed class JoinTokenResponse { public string joinToken; public int expiresInSeconds; }
    [Serializable] internal sealed class ErrorBody { public string error; }

    /// <summary>
    /// U-2 spike: a dedicated UnityWebRequest client for the server's /api/v1 endpoints (approved
    /// direction: separate from the Colyseus SDK's client.Http, so guest and join tokens never share
    /// a field). Exact-key JSON bodies, Content-Type application/json, Bearer auth.
    /// Tokens are never logged (see <see cref="Redact"/>).
    /// </summary>
    public sealed class SpikeHttp
    {
        private readonly string baseUrl;

        public SpikeHttp(string baseUrl) { this.baseUrl = baseUrl.TrimEnd('/'); }

        public static string Redact(string token) => string.IsNullOrEmpty(token) ? "(none)" : "…" + token.Substring(Math.Max(0, token.Length - 4));

        /// <param name="jsonBody">Exact JSON text to send; null sends no body at all (for negative tests).</param>
        public async Task<ApiResult> Post(string path, string bearer, string jsonBody)
        {
            using (var req = new UnityWebRequest(baseUrl + "/api/v1/" + path, UnityWebRequest.kHttpVerbPOST))
            {
                if (jsonBody != null)
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(jsonBody)) { contentType = "application/json" };
                    req.SetRequestHeader("Content-Type", "application/json");
                }
                if (!string.IsNullOrEmpty(bearer)) req.SetRequestHeader("Authorization", "Bearer " + bearer);
                req.downloadHandler = new DownloadHandlerBuffer();
                req.timeout = 15;

                var tcs = new TaskCompletionSource<bool>();
                req.SendWebRequest().completed += _ => tcs.TrySetResult(true);
                await tcs.Task;

                var result = new ApiResult { status = req.responseCode, body = req.downloadHandler?.text };
                if (req.result == UnityWebRequest.Result.ConnectionError)
                {
                    throw new IOException("HTTP connection error for /api/v1/" + path + ": " + req.error);
                }
                if (!result.ok && !string.IsNullOrEmpty(result.body))
                {
                    try { result.error = JsonUtility.FromJson<ErrorBody>(result.body)?.error; } catch (ArgumentException) { }
                }
                return result;
            }
        }

        public async Task<GuestCredential> CreateGuest(string platform)
        {
            var r = await Post("guest", null, "{\"clientVersion\":\"" + Application.version + "\",\"platform\":\"" + platform + "\"}");
            if (!r.ok) throw new InvalidOperationException("POST /guest failed: " + r.status + " " + r.error);
            return JsonUtility.FromJson<GuestCredential>(r.body);
        }

        public async Task<GuestCredential> RefreshGuest(string guestToken)
        {
            var r = await Post("guest/refresh", guestToken, "{}");
            if (!r.ok) throw new InvalidOperationException("POST /guest/refresh failed: " + r.status + " " + r.error);
            return JsonUtility.FromJson<GuestCredential>(r.body);
        }

        /// <summary>A fresh single-use join token (keep it in memory only; use it for one matchmaking call).</summary>
        public async Task<string> NewJoinToken(string guestToken)
        {
            var r = await Post("session", guestToken, "{}");
            if (!r.ok) throw new InvalidOperationException("POST /session failed: " + r.status + " " + r.error);
            var t = JsonUtility.FromJson<JoinTokenResponse>(r.body);
            if (t.expiresInSeconds != 600) throw new InvalidOperationException("unexpected expiresInSeconds " + t.expiresInSeconds);
            return t.joinToken;
        }
    }
}
