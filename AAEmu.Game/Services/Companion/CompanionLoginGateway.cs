using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Asgard.Companion;

namespace AAEmu.Game.Services.Companion;

public interface ICompanionLoginGateway
{
    Task<CompanionChallenge> Challenge(string user, IPAddress address, CancellationToken ct);
    Task<uint?> Authenticate(CompanionLogin login, IPAddress address, CancellationToken ct);
    Task<string> Launch(uint accountId, string user, IPAddress address, CancellationToken ct);
}

public sealed class CompanionLoginGateway : ICompanionLoginGateway, IDisposable
{
    private readonly HttpClient _client;
    public CompanionLoginGateway(string baseUrl, string secret)
    {
        var uri = new Uri(baseUrl);
        if (uri.Scheme != "http" || !IPAddress.TryParse(uri.Host, out var ip) || !IPAddress.IsLoopback(ip) ||
            uri.AbsolutePath != "/" || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || string.IsNullOrEmpty(secret))
            throw new InvalidOperationException("Companion login bridge requires an explicit loopback HTTP address and server secret");
        _client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        { BaseAddress = uri, Timeout = TimeSpan.FromSeconds(10) };
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret);
    }
    private async Task<T> Send<T>(string operation, string user, IPAddress ip, CancellationToken ct, string proof = "", uint accountId = 0)
    {
        using var r = await _client.PostAsJsonAsync("asgard/internal/companion",
            new { operation, username = user, address = ip.ToString(), proof, accountId }, ct);
        if (r.StatusCode == HttpStatusCode.Unauthorized) return default;
        r.EnsureSuccessStatusCode();
        return await r.Content.ReadFromJsonAsync<T>(ct);
    }
    private sealed record AuthResult(uint AccountId);
    private sealed record LaunchResult(string Token);
    public Task<CompanionChallenge> Challenge(string user, IPAddress address, CancellationToken ct) => Send<CompanionChallenge>("challenge", user, address, ct);
    public async Task<uint?> Authenticate(CompanionLogin login, IPAddress address, CancellationToken ct) =>
        (await Send<AuthResult>("authenticate", login.Username, address, ct, login.Proof))?.AccountId;
    public async Task<string> Launch(uint accountId, string user, IPAddress address, CancellationToken ct) =>
        (await Send<LaunchResult>("launch", user, address, ct, accountId: accountId))?.Token;
    public void Dispose() => _client.Dispose();
}
