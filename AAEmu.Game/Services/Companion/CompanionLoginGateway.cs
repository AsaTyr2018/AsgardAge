using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Asgard.Companion;

namespace AAEmu.Game.Services.Companion;

public sealed record CompanionAuthenticated(uint AccountId,string Stamp);
public sealed record CompanionSecurityReply(CompanionSecurityResult Result,string Stamp);
public interface ICompanionLoginGateway
{
    Task<CompanionChallenge> Challenge(string user, IPAddress address, CancellationToken ct);
    Task<uint?> Authenticate(CompanionLogin login, IPAddress address, CancellationToken ct);
    Task<string> Launch(uint accountId, string user, IPAddress address, CancellationToken ct);
    async Task<CompanionAuthenticated> AuthenticateSession(CompanionLogin request,IPAddress address,CancellationToken ct)
    {var id=await Authenticate(request,address,ct);return id is null?null:new(id.Value,"");}
    Task<bool> ValidateSession(uint id,string stamp,IPAddress address,CancellationToken ct)=>Task.FromResult(true);
    Task<string> LaunchAuthorized(uint id,string user,string stamp,IPAddress address,CancellationToken ct)=>Launch(id,user,address,ct);
    Task<CompanionSecurityStatus> SecurityStatus(uint id,string stamp,IPAddress address,CancellationToken ct)=>Task.FromResult(new CompanionSecurityStatus(false,0));
    Task<CompanionSecurityReply> SecurityChange(uint id,string stamp,string operation,CompanionSecurityRequest request,IPAddress address,CancellationToken ct)=>
        Task.FromResult(new CompanionSecurityReply(new(false,"Account security is currently unavailable."),""));
    Task<CompanionRegistrationResult> Register(CompanionRegistration request,IPAddress address,CancellationToken ct) =>
        Task.FromResult(new CompanionRegistrationResult(false,"Registration is currently unavailable."));
    Task<CompanionRegistrationResult> VerifyRegistration(CompanionRegistrationConfirmation request,IPAddress address,CancellationToken ct) =>
        Task.FromResult(new CompanionRegistrationResult(false,"Registration is currently unavailable."));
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
        { BaseAddress = uri, Timeout = TimeSpan.FromSeconds(20) };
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
        (await AuthenticateSession(login,address,ct))?.AccountId;
    private async Task<T> Bridge<T>(object body,CancellationToken ct)
    {
        using var r=await _client.PostAsJsonAsync("asgard/internal/companion",body,ct);
        if(r.StatusCode==HttpStatusCode.Unauthorized)return default;
        r.EnsureSuccessStatusCode();return await r.Content.ReadFromJsonAsync<T>(ct);
    }
    public Task<CompanionAuthenticated> AuthenticateSession(CompanionLogin login,IPAddress address,CancellationToken ct)=>
        Bridge<CompanionAuthenticated>(new{operation="authenticate",username=login.Username,address=address.ToString(),proof=login.Proof,secondFactor=login.SecondFactor},ct);
    public Task<bool> ValidateSession(uint id,string stamp,IPAddress address,CancellationToken ct)=>
        Bridge<bool>(new{operation="validate-session",username="session",address=address.ToString(),accountId=id,stamp},ct);
    public async Task<string> LaunchAuthorized(uint id,string user,string stamp,IPAddress address,CancellationToken ct)=>
        (await Bridge<LaunchResult>(new{operation="launch",username=user,address=address.ToString(),accountId=id,stamp},ct))?.Token;
    public Task<CompanionSecurityStatus> SecurityStatus(uint id,string stamp,IPAddress address,CancellationToken ct)=>
        Bridge<CompanionSecurityStatus>(new{operation="security-status",username="session",address=address.ToString(),accountId=id,stamp},ct);
    public Task<CompanionSecurityReply> SecurityChange(uint id,string stamp,string operation,CompanionSecurityRequest request,IPAddress address,CancellationToken ct)=>
        Bridge<CompanionSecurityReply>(new{operation="security-change",username="session",address=address.ToString(),accountId=id,stamp,securityOperation=operation,security=request},ct);
    public async Task<string> Launch(uint accountId, string user, IPAddress address, CancellationToken ct) =>
        (await Send<LaunchResult>("launch", user, address, ct, accountId: accountId))?.Token;
    private async Task<CompanionRegistrationResult> Registration(string operation,object request,IPAddress address,CancellationToken ct)
    {
        using var r=await _client.PostAsJsonAsync("asgard/internal/companion",new {operation,username="registration",address=address.ToString(),
            registration=operation=="register"?request:null,confirmation=operation=="verify-registration"?request:null},ct);
        r.EnsureSuccessStatusCode();return await r.Content.ReadFromJsonAsync<CompanionRegistrationResult>(ct);
    }
    public Task<CompanionRegistrationResult> Register(CompanionRegistration request,IPAddress address,CancellationToken ct)=>Registration("register",request,address,ct);
    public Task<CompanionRegistrationResult> VerifyRegistration(CompanionRegistrationConfirmation request,IPAddress address,CancellationToken ct)=>Registration("verify-registration",request,address,ct);
    public void Dispose() => _client.Dispose();
}
