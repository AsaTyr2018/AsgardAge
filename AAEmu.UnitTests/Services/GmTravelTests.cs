using System.Text.Json;
using AAEmu.Game;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.World;
using AAEmu.Game.Models.Game.World.Transform;
using AAEmu.Game.Services.Mcp;
using AAEmu.UnitTests.Utils;
using AAEmu.UnitTests.Utils.Mocks;

namespace AAEmu.UnitTests.Services;

[NotInParallel]
public sealed class GmTravelTests
{
    private static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);

    [Test]
    public async Task ColdPrepareAndTravel_NeverMoveOrCheckpointUntilExactCopyAndContentAreReady()
    {
        using var f = new Fixture();
        var first = Json(f.Service.Travel(f.Player, "DEV-RACE"));
        await Assert.That(first.GetProperty("ready").GetBoolean()).IsFalse();
        await Assert.That(f.Runtime.Starts).IsEqualTo(1);
        await Assert.That(f.Runtime.Landings).IsEqualTo(0);
        await Assert.That(File.Exists(f.StorePath)).IsFalse();
        // A loaded instance with the same zone key must not satisfy this preview's gate.
        f.Runtime.Loaded.Add((291, 99));
        var wrongCopy = Json(f.Service.Prepare("DEV-RACE"));
        await Assert.That(wrongCopy.GetProperty("ready").GetBoolean()).IsFalse();
        await Assert.That(f.Runtime.ContentCalls).IsEqualTo(0);
        f.Runtime.Loaded.Add((291, f.Race.Id));
        var ready = Json(f.Service.Prepare("DEV-RACE"));
        await Assert.That(ready.GetProperty("ready").GetBoolean()).IsTrue();
        f.Service.Prepare("DEV-RACE");
        await Assert.That(f.Runtime.Starts).IsEqualTo(1);
        await Assert.That(f.Runtime.ContentCalls).IsEqualTo(1);
        f.Service.Travel(f.Player, "DEV-RACE");
        await Assert.That(f.Runtime.Landings).IsEqualTo(1);
        await Assert.That(f.Player.ParentWorld).IsEqualTo(f.Race);
        await Assert.That(f.Store.Get(f.Player.Id).WorldName).IsEqualTo("main_world");
    }

    [Test]
    public async Task Return_RequestsColdMainZoneWithoutMovingOrOverwritingDurableCheckpoint()
    {
        using var f = new Fixture();
        var saved = f.Service.Checkpoint(f.Player);
        f.ReadyRace(); f.Service.Travel(f.Player, "DEV-RACE");
        f.Runtime.Loaded.Remove((184, f.Main.Id));
        var cold = Json(f.Service.Return(f.Player));
        await Assert.That(cold.GetProperty("playerMoved").GetBoolean()).IsFalse();
        await Assert.That(f.Runtime.RequestedMain).IsEqualTo(184u);
        await Assert.That(f.Player.ParentWorld).IsEqualTo(f.Race);
        await Assert.That(new GmTravelCheckpointStore(f.StorePath).Get(f.Player.Id)).IsEqualTo(saved);
        f.Runtime.Loaded.Add((184, f.Main.Id));
        f.Service.Return(f.Player);
        await Assert.That(f.Player.ParentWorld).IsEqualTo(f.Main);
        await Assert.That(f.Player.Transform.World.Position.X).IsEqualTo(saved.Point.X);
        await Assert.That(f.Store.Get(f.Player.Id)).IsEqualTo(saved);
    }

    [Test]
    public async Task Checkpoint_CannotBeReplacedFromPreviewAndSurvivesFreshService()
    {
        using var f = new Fixture();
        var before = f.Service.Checkpoint(f.Player);
        f.ReadyRace(); f.Service.Travel(f.Player, "DEV-RACE");
        Assert.Throws<InvalidOperationException>(() => f.Service.Checkpoint(f.Player, replace: true));
        var restarted = new GmTravelService(f.World.Object, f.Runtime, new(f.StorePath));
        restarted.Return(f.Player);
        await Assert.That(f.Player.ParentWorld).IsEqualTo(f.Main);
        await Assert.That(f.Store.Get(f.Player.Id)).IsEqualTo(before);
    }

    [Test]
    public async Task OccupiedPreview_CannotUnloadOrStartAnotherWorld()
    {
        using var f = new Fixture();
        f.ReadyRace(); f.Service.Travel(f.Player, "DEV-RACE");
        Assert.Throws<InvalidOperationException>(() => f.Service.Unload());
        Assert.Throws<InvalidOperationException>(() => f.Service.Prepare("DEV-ANIMATION"));
        await Assert.That(f.Runtime.Removes).IsEqualTo(0);
        f.Service.Return(f.Player);
        f.Service.Unload();
        await Assert.That(f.Runtime.Removes).IsEqualTo(1);
    }

    [Test]
    public async Task FailedHostStart_IsRemovedAndNeverMovesPlayer()
    {
        using var f = new Fixture(); f.Runtime.StartSucceeds = false;
        Assert.Throws<InvalidOperationException>(() => f.Service.Prepare("DEV-RACE"));
        await Assert.That(f.Runtime.Removes).IsEqualTo(1);
        await Assert.That(f.Runtime.Landings).IsEqualTo(0);
        await Assert.That(File.Exists(f.StorePath)).IsFalse();
    }

    [Test]
    public async Task FailedContentOrTimeout_CannotMoveAndCanBeReleased()
    {
        using var f = new Fixture(); f.Runtime.ContentFails = true;
        f.Runtime.Loaded.Add((291, f.Race.Id));
        var prepared = Json(f.Service.Prepare("DEV-RACE"));
        await Assert.That(prepared.GetProperty("state").GetString()).IsEqualTo("failed");
        f.Service.Travel(f.Player, "DEV-RACE");
        await Assert.That(f.Runtime.Landings).IsEqualTo(0);
        f.Service.Unload();
        f.Runtime.Loaded.Remove((291, f.Race.Id)); f.Runtime.ContentFails = false;
        f.Service.Prepare("DEV-RACE"); f.Now += TimeSpan.FromHours(1);
        var timedOut = Json(f.Service.Prepare("DEV-RACE"));
        await Assert.That(timedOut.GetProperty("state").GetString()).IsEqualTo("failed");
        f.Service.Unload();
        await Assert.That(f.Runtime.Removes).IsEqualTo(2);
    }

    [Test]
    public async Task InvalidCoordinatesAndHeldBackAlias_DoNotCreateWorlds()
    {
        using var f = new Fixture();
        Assert.Throws<ArgumentOutOfRangeException>(() => f.Service.Teleport(f.Player, "racing_test_world", 291, new(float.NaN, 0, 0)));
        Assert.Throws<InvalidOperationException>(() => f.Service.Teleport(f.Player, "racing_test_world", 291, new(999999, 999999, 20)));
        Assert.Throws<InvalidOperationException>(() => f.Service.Prepare("DEV-MIRROR-BACKUP"));
        Assert.Throws<ArgumentException>(() => f.Service.Prepare("unknown"));
        await Assert.That(f.Runtime.Starts).IsEqualTo(0);
    }

    [Test]
    public async Task LandingFailure_PreservesCheckpointAndPendingClientMoveIsNotReplaced()
    {
        using var f = new Fixture(); f.ReadyRace(); f.Runtime.LandSucceeds = false;
        using var sus = new SingletonScope<SusManager>(new SusManager(f.World.Object));
        Assert.Throws<InvalidOperationException>(() => f.Service.Travel(f.Player, "DEV-RACE"));
        await Assert.That(f.Store.Get(f.Player.Id).WorldName).IsEqualTo("main_world");
        f.Player.DisabledSetPosition = true;
        Assert.Throws<InvalidOperationException>(() => f.Service.Travel(f.Player, "DEV-RACE"));
        await Assert.That(f.Runtime.Landings).IsEqualTo(1);
    }

    [Test]
    public async Task ProductionLanding_RefusesWrongNativeCopyEvenIfZoneKeyIsLoadedElsewhere()
    {
        using var f = new Fixture();
        var authority = WorldIntegration.ZoneAuthority;
        var exact = WorldIntegration.IsZoneInstanceLoaded;
        var any = WorldIntegration.IsZoneLoaded;
        try
        {
            WorldIntegration.ZoneAuthority = true;
            WorldIntegration.IsZoneInstanceLoaded = (_, _) => false;
            WorldIntegration.IsZoneLoaded = _ => true;
            var applied = new GmTravelRuntime().Land(f.Player, f.Race, 291, new(3712, 4608, 146.15f));
            await Assert.That(applied).IsFalse();
            await Assert.That(f.Player.ParentWorld).IsEqualTo(f.Main);
        }
        finally
        {
            WorldIntegration.ZoneAuthority = authority;
            WorldIntegration.IsZoneInstanceLoaded = exact;
            WorldIntegration.IsZoneLoaded = any;
        }
    }

    [Test]
    public async Task Return_RefusesReusedInstanceIdOrMissingWorld()
    {
        using var f = new Fixture(); f.Service.Checkpoint(f.Player);
        f.World.GetWorld(f.Main.Id).Returns((WorldInstance)null);
        Assert.Throws<InvalidOperationException>(() => f.Service.Return(f.Player));
        await Assert.That(f.Runtime.Landings).IsEqualTo(0);
        await Assert.That(f.Store.Get(f.Player.Id)).IsNotNull();
    }

    private sealed class Fixture : IDisposable
    {
        private readonly IDisposable _scope = TestDungeonWorld.InstallWorldManager();
        public readonly WorldInstance Main = TestDungeonWorld.CreateSizedWorld(0, 0, 1, 1, 184);
        public readonly WorldInstance Race = TestDungeonWorld.CreateSizedWorld(11, 0, 5, 5, 291);
        public readonly WorldInstance Animation = TestDungeonWorld.CreateSizedWorld(12, 0, 1, 1, 237);
        public readonly CharacterMock Player = new() { Id = 42, ObjId = 42, Name = "Testhero" };
        public readonly Mock<IWorldManager> World = Mock.Of<IWorldManager>();
        public readonly FakeRuntime Runtime = new();
        public readonly string StorePath = Path.Combine(Path.GetTempPath(), "asgard-travel-" + Guid.NewGuid().ToString("N"), "returns.json");
        public readonly GmTravelCheckpointStore Store;
        public readonly GmTravelService Service;
        public DateTime Now = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);
        public Fixture()
        {
            Main.Template.Name = "main_world"; Main.Template.Id = 0;
            Race.Template.Name = "racing_test_world"; Race.Template.Id = 1;
            Animation.Template.Name = "animation_world"; Animation.Template.Id = 2;
            Player.ParentWorld = Main;
            Player.Transform.KeepZoneQuietly(184);
            Player.Transform.Local.SetPosition(128, 128, 20);
            var worlds = new List<WorldInstance> { Main };
            World.MainWorld.Returns(Main);
            World.GetWorlds().Returns(() => worlds.ToArray());
            World.GetAllCharacters().Returns([Player]);
            World.GetWorld(Any<uint>()).Returns((uint id) => worlds.FirstOrDefault(w => w.Id == id));
            foreach (var w in new[] { Main, Race, Animation }) World.GetWorldTemplateByName(w.Template.Name).Returns(w.Template);
            World.CreateWorldInstance(Race.Template, 0, false, 0, Any<Character>()).Returns(() => { worlds.Add(Race); return Race; });
            World.CreateWorldInstance(Animation.Template, 0, false, 0, Any<Character>()).Returns(() => { worlds.Add(Animation); return Animation; });
            World.GetZoneId(Any<WorldTemplate>(), Any<float>(), Any<float>()).Returns((WorldTemplate t, float x, float y) =>
                x >= 0 && y >= 0 && x < t.CellX * 1024 && y < t.CellY * 1024 ? t.ZoneKeys[0] : 0u);
            Runtime.Removing = w => worlds.Remove(w);
            Runtime.Loaded.Add((184, 0));
            Store = new(StorePath); Service = new(World.Object, Runtime, Store, () => Now);
        }
        public void ReadyRace() { Runtime.Loaded.Add((291, Race.Id)); Service.Prepare("DEV-RACE"); }
        public void Dispose()
        {
            Main.Dispose(); Race.Dispose(); Animation.Dispose(); _scope.Dispose();
            var dir = Path.GetDirectoryName(StorePath)!;
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    private sealed class FakeRuntime : IGmTravelRuntime
    {
        public HashSet<(uint, uint)> Loaded { get; } = [];
        public int Starts, Removes, Landings, ContentCalls;
        public uint RequestedMain;
        public bool StartSucceeds = true, ContentFails, LandSucceeds = true;
        public Action<WorldInstance> Removing;
        public bool IsReady(uint zoneKey, uint instanceId) => Loaded.Contains((zoneKey, instanceId));
        public bool Start(WorldInstance world, uint zoneKey) { Starts++; return StartSucceeds; }
        public bool RequestMain(uint zoneKey) { RequestedMain = zoneKey; return true; }
        public void PrepareContent(WorldInstance world) { ContentCalls++; if (ContentFails) throw new IOException(); }
        public void Remove(WorldInstance world) { Removes++; Removing?.Invoke(world); }
        public bool Land(Character character, WorldInstance world, uint zoneKey, GmTravelPoint point)
        {
            Landings++;
            if (!LandSucceeds) return false;
            character.ParentWorld = world;
            character.Transform.KeepZoneQuietly(zoneKey);
            character.Transform.Local.SetPosition(point.X, point.Y, point.Z);
            return true;
        }
    }
}
