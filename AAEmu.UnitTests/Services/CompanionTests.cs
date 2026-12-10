using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models;
using AAEmu.Game.Services.Companion;
using AAEmu.Login.Core.Authentication;
using AAEmu.UnitTests.Utils.Mocks;
using Asgard.Companion;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace AAEmu.UnitTests.Services;

public sealed class CompanionTests
{
    private sealed class SecurityLogin : ICompanionLoginGateway
    {
        public string Stamp=new('A',64);public uint ChangedAccount;
        public Task<CompanionChallenge> Challenge(string user,IPAddress address,CancellationToken ct)=>throw new NotSupportedException();
        public Task<uint?> Authenticate(CompanionLogin request,IPAddress address,CancellationToken ct)=>Task.FromResult<uint?>(42);
        public Task<CompanionAuthenticated> AuthenticateSession(CompanionLogin request,IPAddress address,CancellationToken ct)=>Task.FromResult(new CompanionAuthenticated(42,Stamp));
        public Task<bool> ValidateSession(uint id,string stamp,IPAddress address,CancellationToken ct)=>Task.FromResult(id==42&&stamp==Stamp);
        public Task<string> Launch(uint id,string user,IPAddress address,CancellationToken ct)=>throw new NotSupportedException();
        public Task<CompanionSecurityReply> SecurityChange(uint id,string stamp,string operation,CompanionSecurityRequest request,IPAddress address,CancellationToken ct)
        {ChangedAccount=id;Stamp=new('B',64);return Task.FromResult(new CompanionSecurityReply(new(true,"Changed"),Stamp));}
    }
    [Test]
    public async Task SecurityChangesAreOwnedRefreshTheCurrentSessionAndRevokeOtherSessions()
    {
        var builder=WebApplication.CreateSlimBuilder();builder.Logging.ClearProviders();builder.WebHost.UseUrls("http://127.0.0.1:0");CompanionApi.ConfigureServices(builder.Services);
        await using var app=builder.Build();var gateway=new SecurityLogin();var api=new CompanionApi(gateway,new Data(),new AppConfiguration());
        app.UseRouting();app.UseRateLimiter();app.Use(async(ctx,next)=>{await api.Authorize(ctx);if(ctx.Response.StatusCode!=401)await next();});api.Map(app);await app.StartAsync();
        using var first=new HttpClient{BaseAddress=new(app.Urls.Single())};using var other=new HttpClient{BaseAddress=first.BaseAddress};
        async Task<CompanionSession> SignIn(HttpClient c)
        {using var r=await c.PostAsJsonAsync("/companion/login",new CompanionLogin("Player",new string('a',87)));return (await r.Content.ReadFromJsonAsync<CompanionSession>())!;}
        var a=await SignIn(first);var b=await SignIn(other);
        first.DefaultRequestHeaders.Authorization=new("Bearer",a.Token);other.DefaultRequestHeaders.Authorization=new("Bearer",b.Token);
        using var change=await first.PostAsJsonAsync("/companion/security/password",new{currentPassword="test-password",newPassword="different-password",code="",accountId=999});
        await Assert.That(change.StatusCode).IsEqualTo(HttpStatusCode.OK);await Assert.That(gateway.ChangedAccount).IsEqualTo(42u);
        await Assert.That((await first.GetAsync("/companion/me")).StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That((await other.GetAsync("/companion/me")).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await app.StopAsync();
    }
    [Test]
    public async Task Sessions_AreIpBoundExpiringAndRevocable()
    {
        var clock = new Clock();var store = new CompanionSessions(clock);var ip = IPAddress.Parse("192.0.2.12");
        var session = store.Create(42, "Player", ip);
        await Assert.That(store.Find(session.Token, ip)?.AccountId).IsEqualTo((uint?)42);
        await Assert.That(store.Find(session.Token, IPAddress.Parse("192.0.2.13"))).IsNull();
        store.Revoke(session.Token);await Assert.That(store.Find(session.Token, ip)).IsNull();
        session = store.Create(42, "Player", ip);clock.Now = clock.Now.AddHours(9);
        await Assert.That(store.Find(session.Token, ip)).IsNull();
    }
    [Test]
    public async Task InternalBridge_RejectsLanAndWrongSecret()
    {
        await Assert.That(CompanionBridge.IsAllowed(IPAddress.Loopback, "Bearer shared", "shared")).IsTrue();
        await Assert.That(CompanionBridge.IsAllowed(IPAddress.Parse("192.0.2.1"), "Bearer shared", "shared")).IsFalse();
        await Assert.That(CompanionBridge.IsAllowed(IPAddress.Loopback, "Bearer wrong", "shared")).IsFalse();
        Assert.Throws<InvalidOperationException>(() => new CompanionLoginGateway("http://192.0.2.63:1238/", "shared"));
    }
    [Test]
    public async Task PlayerApi_LoginOwnDataAutomaticAuctionPagesAndLogout()
    {
        var builder = WebApplication.CreateSlimBuilder();builder.Logging.ClearProviders();builder.WebHost.UseUrls("http://127.0.0.1:0");
        CompanionApi.ConfigureServices(builder.Services);
        await using var app = builder.Build();var data = new Data();var atlas = new FakeAtlas();var api = new CompanionApi(new Login(), data, new AppConfiguration(), atlas: atlas);
        app.UseRouting();app.UseRateLimiter();app.Use(async (ctx, next) => { await api.Authorize(ctx);if (ctx.Response.StatusCode != 401) await next(); });api.Map(app);
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        await Assert.That((await client.GetAsync("/companion/auctions")).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        foreach (var endpoint in new[] { "maps", "maps/live", "maps/z9/image", "project", "items/8337", "icons/1107", "resources", "characters/3" })
            await Assert.That((await client.GetAsync("/companion/" + endpoint)).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new string('a', 64));
        await Assert.That((await client.GetAsync("/companion/me")).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        var denied = await client.PostAsJsonAsync("/companion/login", new CompanionLogin("Player", new string('b', 87)));
        await Assert.That(denied.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        var response = await client.PostAsJsonAsync("/companion/login", new CompanionLogin("Player", new string('a', 87)));
        var session = await response.Content.ReadFromJsonAsync<CompanionSession>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.Token);
        var overview = await client.GetFromJsonAsync<CompanionOverview>("/companion/me?accountId=999");
        await Assert.That(data.LastAccount).IsEqualTo(42u);
        await Assert.That(overview!.Username).IsEqualTo("Player");
        var character=await client.GetFromJsonAsync<CompanionCharacterDetail>("/companion/characters/3?accountId=999");
        await Assert.That(data.LastAccount).IsEqualTo(42u);
        await Assert.That(character!.Character.Id).IsEqualTo(3u);
        await Assert.That((await client.GetAsync("/companion/characters/999")).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That((await client.GetAsync("/companion/characters/3?lang=cn")).StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        var resources=await client.GetFromJsonAsync<CompanionResourceCatalog>("/companion/resources");
        await Assert.That(resources!.Nodes.Length).IsEqualTo(1);
        await Assert.That(resources.Types[0].Kind).IsEqualTo("Standard");
        await Assert.That((await client.GetAsync("/companion/maps")).StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That((await client.GetAsync("/companion/project")).StatusCode).IsEqualTo(HttpStatusCode.OK);
        await client.GetAsync("/companion/maps/live?accountId=999");
        await Assert.That(atlas.Account).IsEqualTo(42u);
        var page = await client.GetAsync("/companion/auctions");
        await Assert.That(page.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var rows = await page.Content.ReadFromJsonAsync<CompanionPage<CompanionAuction>>();
        await Assert.That(rows!.Total).IsEqualTo(1);
        using var same = new HttpRequestMessage(HttpMethod.Get, "/companion/auctions");same.Headers.IfNoneMatch.Add(page.Headers.ETag!);
        await Assert.That((await client.SendAsync(same)).StatusCode).IsEqualTo(HttpStatusCode.NotModified);
        data.Count = 2;
        using var changed = new HttpRequestMessage(HttpMethod.Get, "/companion/auctions");changed.Headers.IfNoneMatch.Add(page.Headers.ETag!);
        await Assert.That((await client.SendAsync(changed)).StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That((await client.GetAsync("/companion/auctions?size=999999")).StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await client.PostAsync("/companion/logout", null);
        await Assert.That((await client.GetAsync("/companion/me")).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await app.StopAsync();
    }
    [Test]
    public async Task Trading_RequiresOwnOnlineCharacterAndDeduplicatesRequests()
    {
        var world = Mock.Of<IWorldManager>();var house = Mock.Of<IAuctionManager>();
        var character = new CharacterMock { Id = 3, AccountId = 42, Name = "Player" };
        world.GetCharacterById(3).Returns(character);
        var request = new CompanionTradeRequest(Guid.NewGuid(), 3, 5, "buyout", 100, 100, 0, 1, 500);
        var calls = 0;
        house.CompanionTrade(character, request).Returns(() => { calls++;return new CompanionTradeReceipt(true, "Bought", 100, true); });
        var trading = new CompanionTrading(world.Object, house.Object);
        await Assert.That(trading.Trade(99, request).Success).IsFalse();
        await Assert.That(trading.Trade(42, request).Success).IsTrue();
        await Assert.That(trading.Trade(42, request).Success).IsTrue();
        await Assert.That(trading.Trade(42, request with { Amount = 200 }).Success).IsFalse();
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(trading.Trade(42, request with { RequestId = Guid.NewGuid(), CharacterId = 100 }).Success).IsFalse();
    }
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = DateTimeOffset.UtcNow;public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class FakeAtlas : ICompanionWorldData
    {
        public uint Account;
        public CompanionAtlas Atlas() => new([],[]);
        public CompanionMapLive Live(uint accountId) { Account=accountId;return new(DateTimeOffset.UtcNow,[]); }
        public string Image(string key) => null;
        public CompanionProject Project() => new(DateTimeOffset.UtcNow,"test",[]);
        public CompanionResourceCatalog Resources()=>new([new(1671,"Iron Vein","Mining")],[new(1,1671,"main_world",10,20,30)],DateTimeOffset.UtcNow,"test");
    }
    private sealed class Login : ICompanionLoginGateway
    {
        public Task<CompanionChallenge> Challenge(string user, IPAddress address, CancellationToken ct) => Task.FromResult(new CompanionChallenge(new string('a',43), "salt", 1000));
        public Task<uint?> Authenticate(CompanionLogin login, IPAddress address, CancellationToken ct) => Task.FromResult<uint?>(login.Proof == new string('a',87) ? 42u : null);
        public Task<string> Launch(uint accountId, string user, IPAddress address, CancellationToken ct) => Task.FromResult("one-use-game-proof");
    }
    private sealed class Data : ICompanionData
    {
        public uint LastAccount;public int Count = 1;
        public CompanionCharacterDetail Character(uint accountId,uint characterId,string language)
        {
            LastAccount=accountId;
            return accountId==42&&characterId==3?new(new(3,"Player",15,"Firran","Archery",0,0,false,196),"Female",0,0,0,[],[],DateTimeOffset.UtcNow):null;
        }
        public CompanionOverview Overview(uint accountId, string username) { LastAccount = accountId;return new(username, 0, 4, 133, 2000, 0, 0, 0, 0, []); }
        public CompanionPage<CompanionAuction> Auctions(CompanionQuery query) => new([], Count, 1, 100, DateTimeOffset.UtcNow);
        public CompanionPage<CompanionItem> Items(CompanionQuery query) => new([], 0, 1, 100, DateTimeOffset.UtcNow);
    }
}
