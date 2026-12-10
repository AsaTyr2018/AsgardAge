using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using Asgard.Companion;

namespace AsgardLauncher;

internal sealed class CompanionClient : IDisposable, ICompanionAuctionClient, ICompanionRegistrationClient,ICompanionSecurityClient
{
    private readonly HttpClient _http;
    private string? _token;
    private string? _auctionEtag, _auctionUrl;
    public CompanionClient()
    {
        var handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false };
        handler.ServerCertificateCustomValidationCallback = (_, certificate, chain, errors) =>
        {
            if (certificate is null || (errors & (SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateNotAvailable)) != 0) return false;
            var ca=ServerProfile.Current.RootCertificate;
            if(string.IsNullOrWhiteSpace(ca))return errors==SslPolicyErrors.None;
            using var root = X509Certificate2.CreateFromPem(File.ReadAllText(ca));
            using var validation = new X509Chain();
            validation.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            validation.ChainPolicy.CustomTrustStore.Add(root);
            validation.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            validation.ChainPolicy.ApplicationPolicy.Add(new System.Security.Cryptography.Oid("1.3.6.1.5.5.7.3.1"));
            if (chain is not null) foreach (var element in chain.ChainElements.Cast<X509ChainElement>().Skip(1)) validation.ChainPolicy.ExtraStore.Add(element.Certificate);
            return validation.Build(certificate);
        };
        _http = new HttpClient(handler) { BaseAddress = ServerProfile.Current.Endpoint, Timeout = TimeSpan.FromSeconds(30) };
    }
    private HttpRequestMessage Request(HttpMethod method, string url)
    { var r = new HttpRequestMessage(method, url);if (_token is not null) r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);return r; }
    private static async Task<T> Read<T>(HttpResponseMessage r, CancellationToken ct = default)
    {
        if (r.StatusCode == HttpStatusCode.Unauthorized) throw new UnauthorizedAccessException("Your session is invalid or expired. Please sign in again.");
        if ((int)r.StatusCode == 429) throw new InvalidOperationException("Too many sign-in attempts. Please wait one minute.");
        if (!r.IsSuccessStatusCode) throw new HttpRequestException($"Server temporarily unavailable ({(int)r.StatusCode}).");
        return (await r.Content.ReadFromJsonAsync<T>(cancellationToken: ct)) ?? throw new InvalidOperationException("Empty server response.");
    }
    private async Task<T> Post<T>(string url, object body)
    { using var r = Request(HttpMethod.Post, url);r.Content = JsonContent.Create(body);using var response = await _http.SendAsync(r);return await Read<T>(response); }
    private async Task<T> Get<T>(string url, CancellationToken ct = default)
    { using var r = Request(HttpMethod.Get, url);using var response = await _http.SendAsync(r, ct);return await Read<T>(response, ct); }
    public async Task<CompanionSession> Login(string username, string password,string secondFactor="")
    {
        var challenge = await Post<CompanionChallenge>("challenge", new { username });
        if (challenge.Nonce.Length != 43 || challenge.Salt.Length is < 1 or > 16 || challenge.Rounds is < 1000 or > 1_000_000)
            throw new InvalidOperationException("Invalid server challenge.");
        var proof = await Task.Run(() => LauncherForm.CreateToken(username, password, new Challenge(challenge.Nonce, challenge.Salt, challenge.Rounds)));
        var session = await Post<CompanionSession>("login", new CompanionLogin(username, proof,secondFactor));
        _token = session.Token;_auctionEtag = _auctionUrl = null;return session;
    }
    private async Task<CompanionRegistrationResult> Registration(string url,object body,CancellationToken ct)
    {
        using var request=Request(HttpMethod.Post,url);request.Content=JsonContent.Create(body);
        using var response=await _http.SendAsync(request,ct);
        if(response.StatusCode==HttpStatusCode.TooManyRequests)
            return new(false,"Too many registration requests. Please try again later.");
        if(response.StatusCode==HttpStatusCode.BadRequest)
            return new(false,"Check the registration details and try again.");
        return await Read<CompanionRegistrationResult>(response,ct);
    }
    public Task<CompanionRegistrationResult> Register(CompanionRegistration request,CancellationToken ct)=>Registration("register",request,ct);
    public Task<CompanionRegistrationResult> VerifyRegistration(CompanionRegistrationConfirmation request,CancellationToken ct)=>Registration("register/verify",request,ct);
    public Task<CompanionSecurityStatus> SecurityStatus(CancellationToken ct)=>Get<CompanionSecurityStatus>("security",ct);
    public async Task<CompanionSecurityResult> SecurityChange(string operation,CompanionSecurityRequest body,CancellationToken ct)
    {using var request=Request(HttpMethod.Post,"security/"+operation);request.Content=JsonContent.Create(body);using var response=await _http.SendAsync(request,ct);return await Read<CompanionSecurityResult>(response,ct);}
    public async Task Logout()
    {
        try { using var request = Request(HttpMethod.Post, "logout");using var result = await _http.SendAsync(request); }
        finally { _token = null;_auctionEtag = _auctionUrl = null; }
    }
    public Task<CompanionOverview> Overview(CancellationToken ct = default) => Get<CompanionOverview>("me", ct);
    public Task<CompanionCharacterDetail> Character(uint id,CancellationToken ct=default) => Get<CompanionCharacterDetail>("characters/"+id+"?lang="+UiText.Language,ct);
    public Task<CompanionResourceCatalog> Resources(CancellationToken ct=default) => Get<CompanionResourceCatalog>("resources",ct);
    public Task<CompanionAtlas> Atlas() => Get<CompanionAtlas>("maps");
    public Task<CompanionMapLive> MapLive() => Get<CompanionMapLive>("maps/live");
    public Task<CompanionProject> Project() => Get<CompanionProject>("project?lang="+UiText.Language);
    public async Task<Image> MapImage(string key)
    {
        using var request = Request(HttpMethod.Get, "maps/" + Uri.EscapeDataString(key) + "/image");
        using var response = await _http.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.Unauthorized) throw new UnauthorizedAccessException("Sitzung abgelaufen.");
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync();using var source = Image.FromStream(stream);
        return new Bitmap(source);
    }
    public Task<CompanionLaunch> Launch() => Post<CompanionLaunch>("launch", new { });
    public Task<CompanionTradeReceipt> Trade(CompanionTradeRequest request) => Post<CompanionTradeReceipt>("trade", request);
    internal async Task<bool> SessionDenied(string token)
    {
        using var request = Request(HttpMethod.Get, "me");request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _http.SendAsync(request);return response.StatusCode == HttpStatusCode.Unauthorized;
    }
    private static string Query(CompanionQuery q) => $"?q={Uri.EscapeDataString(q.Search)}&page={q.Page}&size={q.PageSize}&seller={q.Seller}&sort={q.Sort}&category={Uri.EscapeDataString(q.Category)}&craftable={q.Craftable.ToString().ToLowerInvariant()}&internal={q.IncludeInternal.ToString().ToLowerInvariant()}&lang={UiText.Language}";
    public async Task<CompanionPage<CompanionAuction>?> Auctions(CompanionQuery query, bool force = false, CancellationToken ct = default)
    {
        var url = "auctions" + Query(query);using var request = Request(HttpMethod.Get, url);
        if (!force && url == _auctionUrl && _auctionEtag is not null) request.Headers.TryAddWithoutValidation("If-None-Match", _auctionEtag);
        using var r = await _http.SendAsync(request, ct);if (r.StatusCode == HttpStatusCode.NotModified) return null;
        var result = await Read<CompanionPage<CompanionAuction>>(r, ct);_auctionEtag = r.Headers.ETag?.ToString();_auctionUrl = url;return result;
    }
    public Task<CompanionPage<CompanionItem>> Items(CompanionQuery query) => Get<CompanionPage<CompanionItem>>("items" + Query(query));
    public Task<CompanionItemDetail> Item(uint id) => Get<CompanionItemDetail>("items/"+id+"?lang="+UiText.Language);
    public async Task<Image?> Icon(uint id)
    {
        if(id==0)return null;
        using var request=Request(HttpMethod.Get,"icons/"+id);
        using var response=await _http.SendAsync(request);
        if(response.StatusCode==HttpStatusCode.NotFound)return null;
        if(response.StatusCode==HttpStatusCode.Unauthorized)throw new UnauthorizedAccessException("Session expired. Please sign in again.");
        response.EnsureSuccessStatusCode();
        using var stream=await response.Content.ReadAsStreamAsync();using var image=Image.FromStream(stream);
        return new Bitmap(image);
    }
    public void Dispose() => _http.Dispose();
}
