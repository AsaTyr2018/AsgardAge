using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models;
using AAEmu.Game.Services.Mcp;
using AAEmu.UnitTests.Utils.Mocks;
using Microsoft.Extensions.Options;

namespace AAEmu.UnitTests.Services;

public class GameMcpServiceTests
{
    [Test]
    [NotInParallel]
    public async Task ColdTeleport_RequestsHostWithoutWaitingOrMovingCharacter()
    {
        var target = new CharacterMock { Id = 42, Name = "Testhero" };
        var template = new AAEmu.Game.Models.Game.World.WorldTemplate { Name = "main_world" };
        // Supply the read-side world cache without invoking the live Transform/WorldManager route.
        typeof(AAEmu.Game.Models.Game.World.GameObject).GetField("_parentWorld",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(target, new AAEmu.Game.Models.Game.World.WorldInstance(template, 0, true, 7));
        var world = Mock.Of<IWorldManager>();
        world.GetCharacter("Testhero").Returns(target);
        world.GetZoneId(template, 10, 20).Returns(282u);
        var tools = new GameMcpTools(world.Object, Mock.Of<IAuctionManager>().Object, Mock.Of<ISaveManager>().Object);
        var authority = AAEmu.Game.WorldIntegration.ZoneAuthority;
        var loaded = AAEmu.Game.WorldIntegration.IsZoneLoaded;
        var request = AAEmu.Game.WorldIntegration.RequestMainWorldZone;
        var ensure = AAEmu.Game.WorldIntegration.EnsureMainWorldZoneLoaded;
        var position = target.Transform.World.Position;
        uint requested = 0;
        try
        {
            AAEmu.Game.WorldIntegration.ZoneAuthority = true;
            AAEmu.Game.WorldIntegration.IsZoneLoaded = _ => false;
            AAEmu.Game.WorldIntegration.RequestMainWorldZone = id => { requested = id; return true; };
            AAEmu.Game.WorldIntegration.EnsureMainWorldZoneLoaded = _ => throw new Exception("MCP must not wait or queue a delayed move");
            Assert.Throws<InvalidOperationException>(() => tools.CharacterTeleport("Testhero", 10, 20, 30));
            await Assert.That(requested).IsEqualTo(282u);
            await Assert.That(target.Transform.World.Position).IsEqualTo(position);
        }
        finally
        {
            AAEmu.Game.WorldIntegration.ZoneAuthority = authority;
            AAEmu.Game.WorldIntegration.IsZoneLoaded = loaded;
            AAEmu.Game.WorldIntegration.RequestMainWorldZone = request;
            AAEmu.Game.WorldIntegration.EnsureMainWorldZoneLoaded = ensure;
        }
    }
    [Test]
    [Arguments("192.0.2.63")]
    [Arguments("0.0.0.0")]
    public async Task NetworkExposure_RejectsInsecureLanAndWildcard(string host)
    {
        var options = Options.Create(new AppConfiguration
        {
            Mcp = new AppConfiguration.McpConfig { Enabled = true, Host = host, Port = 1281, Token = new string('a', 32) }
        });
        var service = new GameMcpService(options, Mock.Of<IWorldManager>().Object,
            Mock.Of<IAuctionManager>().Object, Mock.Of<ISaveManager>().Object);
        var failed = false;
        try { await service.StartAsync(CancellationToken.None); }
        catch (InvalidOperationException) { failed = true; }
        await Assert.That(failed).IsTrue();
    }

    [Test]
    public async Task CharacterTools_ChangeOnlyTheNamedOnlineCharacter()
    {
        var target = new CharacterMock { Id = 42, Name = "Testhero", Money = 100, AccessLevel = 0 };
        var world = Mock.Of<IWorldManager>();
        world.GetCharacter("Testhero").Returns(target);
        var tools = new GameMcpTools(world.Object, Mock.Of<IAuctionManager>().Object, Mock.Of<ISaveManager>().Object);

        var moneyResult = tools.CharacterSetMoney("Testhero", 250);
        var accessResult = tools.CharacterSetAccessLevel("Testhero", 20);
        await Assert.That(target.Money).IsEqualTo(250L);
        await Assert.That(target.AccessLevel).IsEqualTo(20);
        await Assert.That(moneyResult).Contains("\"saved\":false");
        await Assert.That(accessResult).Contains("\"characterAccessLevel\":20");
        Assert.Throws<InvalidOperationException>(() => tools.CharacterSetMoney("Other", 50));
        await Assert.That(target.Money).IsEqualTo(250L);
    }

    [Test]
    public async Task CharacterTools_RejectInvalidInputsBeforeMutation()
    {
        var target = new CharacterMock { Id = 42, Name = "Testhero", Money = 100, AccessLevel = 0 };
        var world = Mock.Of<IWorldManager>();
        world.GetCharacter("Testhero").Returns(target);
        var tools = new GameMcpTools(world.Object, Mock.Of<IAuctionManager>().Object, Mock.Of<ISaveManager>().Object);

        Assert.Throws<ArgumentOutOfRangeException>(() => tools.CharacterSetMoney("Testhero", -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => tools.CharacterSetMoney("Testhero", long.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => tools.CharacterSetAccessLevel("Testhero", 101));
        Assert.Throws<ArgumentOutOfRangeException>(() => tools.CharacterGrantXp("Testhero", 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => tools.CharacterGiveItem("Testhero", 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => tools.CharacterTeleport("Testhero", float.NaN, 0, 0));
        await Assert.That(target.Money).IsEqualTo(100L);
        await Assert.That(target.AccessLevel).IsEqualTo(0);
    }

    [Test]
    public async Task DisabledService_DoesNotRequireAConfiguredToken()
    {
        var service = new GameMcpService(Options.Create(new AppConfiguration()),
            Mock.Of<IWorldManager>().Object, Mock.Of<IAuctionManager>().Object, Mock.Of<ISaveManager>().Object);
        await service.StartAsync(CancellationToken.None);
        await service.StopAsync(CancellationToken.None);
    }

    [Test]
    public async Task EnabledService_RejectsShortToken()
    {
        var options = Options.Create(new AppConfiguration
        {
            Mcp = new AppConfiguration.McpConfig { Enabled = true, Token = "short" }
        });
        var service = new GameMcpService(options, Mock.Of<IWorldManager>().Object,
            Mock.Of<IAuctionManager>().Object, Mock.Of<ISaveManager>().Object);
        var failed = false;
        try { await service.StartAsync(CancellationToken.None); }
        catch (InvalidOperationException) { failed = true; }
        await Assert.That(failed).IsTrue();
    }

    [Test]
    public async Task HttpTransport_RequiresTokenAndExposesWorkingTools()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = (ushort)((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var world = Mock.Of<IWorldManager>();
        world.GetAllCharacters().Returns([]);
        world.GetWorlds().Returns([]);
        var auctions = Mock.Of<IAuctionManager>();
        var saves = Mock.Of<ISaveManager>();
        saves.DoSave().Returns(true);
        var token = new string('a', 32);
        var options = Options.Create(new AppConfiguration
        {
            Mcp = new AppConfiguration.McpConfig { Enabled = true, Host = "127.0.0.1", Port = port, Token = token },
            UpdateHosting = new AppConfiguration.UpdateHostingConfig { Enabled = true, Origin = "http://127.0.0.1:1/updates/" }
        });
        var service = new GameMcpService(options, world.Object, auctions.Object, saves.Object);
        await service.StartAsync(CancellationToken.None);
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
            using var root = await client.GetAsync("");
            await Assert.That(root.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await root.Content.ReadAsStringAsync()).IsEqualTo("AsgardAge");
            await Assert.That(root.Headers.CacheControl?.NoStore).IsTrue();
            using var head = new HttpRequestMessage(HttpMethod.Head, "");
            using var headResponse = await client.SendAsync(head);
            await Assert.That(headResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await headResponse.Content.ReadAsStringAsync()).IsEqualTo("");
            using var postRoot = await client.PostAsync("", null);
            await Assert.That(postRoot.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
            var denied = await client.GetAsync("mcp");
            await Assert.That(denied.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
            using var unavailableUpdates = await client.GetAsync("updates/");
            await Assert.That(unavailableUpdates.StatusCode).IsEqualTo(HttpStatusCode.BadGateway);
            using var writeUpdates = await client.PostAsync("updates/file.zip", null);
            await Assert.That(writeUpdates.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new string('b', 32));
            var wrongToken = await client.GetAsync("mcp");
            await Assert.That(wrongToken.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/event-stream");
            using var initialize = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":0,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-03-26\",\"capabilities\":{},\"clientInfo\":{\"name\":\"test-client\",\"version\":\"1\"}}}", Encoding.UTF8, "application/json");
            var initResponse = await client.PostAsync("mcp", initialize);
            var initBody = await initResponse.Content.ReadAsStringAsync();
            await Assert.That(initResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(initBody).Contains("protocolVersion");

            using var list = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}", Encoding.UTF8, "application/json");
            var listResponse = await client.PostAsync("mcp", list);
            var listBody = await listResponse.Content.ReadAsStringAsync();
            await Assert.That(listResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(listBody).Contains("server_status");
            await Assert.That(listBody).Contains("database_tables");
            await Assert.That(listBody).Contains("save_world");
            await Assert.That(listBody).Contains("character_set_money");
            await Assert.That(listBody).Contains("character_give_item");
            await Assert.That(listBody).Contains("character_teleport");
            await Assert.That(listBody).Contains("character_teleport_world");
            await Assert.That(listBody).Contains("travel_destinations");
            await Assert.That(listBody).Contains("travel_prepare");
            await Assert.That(listBody).Contains("travel_unload");
            await Assert.That(listBody).Contains("character_travel_checkpoint");
            await Assert.That(listBody).Contains("character_travel_return");

            using var status = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"server_status\",\"arguments\":{}}}", Encoding.UTF8, "application/json");
            var statusResponse = await client.PostAsync("mcp", status);
            var statusBody = await statusResponse.Content.ReadAsStringAsync();
            await Assert.That(statusResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(statusBody).Contains("onlinePlayers");

            using var call = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/call\",\"params\":{\"name\":\"save_world\",\"arguments\":{}}}", Encoding.UTF8, "application/json");
            var callResponse = await client.PostAsync("mcp", call);
            var callBody = await callResponse.Content.ReadAsStringAsync();
            await Assert.That(callResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(callBody).Contains("saved");
            await Assert.That(callBody).Contains("true");

            using var browserRequest = new HttpRequestMessage(HttpMethod.Get, "mcp");
            browserRequest.Headers.Add("Origin", "https://example.test");
            var browserResponse = await client.SendAsync(browserRequest);
            await Assert.That(browserResponse.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }
}
