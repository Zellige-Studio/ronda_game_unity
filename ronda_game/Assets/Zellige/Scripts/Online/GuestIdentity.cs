using System;
using System.Threading.Tasks;

namespace Zellige.Online
{
    /// <summary>
    /// The guest lifecycle of contract §2: create once, refresh within 7 days of expiry, and make a
    /// new identity only when the stored one is unusable. Network and rate-limit errors never discard it.
    /// </summary>
    public sealed class GuestIdentity
    {
        private const long RefreshWindowSeconds = 7 * 86400;

        private readonly IServerApi api;
        private readonly ICredentialStore store;
        private readonly Func<long> epochSeconds;

        public GuestIdentity(IServerApi api, ICredentialStore store, Func<long> epochSeconds = null)
        {
            this.api = api;
            this.store = store;
            this.epochSeconds = epochSeconds ?? (() => DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        }

        /// <summary>A join token for one matchmaking call. Kept by the caller in memory only.</summary>
        public async Task<string> NewJoinToken()
        {
            GuestCredential guest = await Ensure();
            try
            {
                return await api.NewJoinToken(guest.token);
            }
            catch (ApiException e) when (e.Name == "AUTH_EXPIRED")
            {
                guest = await RefreshOrCreate(guest);
            }
            catch (ApiException e) when (e.Name == "AUTH_INVALID" || e.Name == "AUTH_REQUIRED")
            {
                store.Clear();
                guest = await Create();
            }
            return await api.NewJoinToken(guest.token);
        }

        private async Task<GuestCredential> Ensure()
        {
            GuestCredential guest = store.Load();
            if (guest == null) return await Create();
            if (guest.expiresAt - epochSeconds() > RefreshWindowSeconds) return guest;
            return await RefreshOrCreate(guest);
        }

        private async Task<GuestCredential> RefreshOrCreate(GuestCredential guest)
        {
            try
            {
                GuestCredential refreshed = await api.RefreshGuest(guest.token);
                store.Save(refreshed);
                return refreshed;
            }
            catch (ApiException e) when (e.Name == "AUTH_EXPIRED" || e.Name == "AUTH_INVALID")
            {
                store.Clear();
                return await Create();
            }
        }

        private async Task<GuestCredential> Create()
        {
            GuestCredential guest = await api.CreateGuest();
            store.Save(guest);
            return guest;
        }
    }
}
