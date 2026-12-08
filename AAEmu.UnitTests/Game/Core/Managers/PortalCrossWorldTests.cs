using System.Runtime.CompilerServices;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers.UnitManagers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Indun;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.World;
using AAEmu.Game.Models.Game.World.Transform;
using AAEmu.UnitTests.Utils;

namespace AAEmu.UnitTests.Game.Core.Managers;

[NotInParallel]
public sealed class PortalCrossWorldTests
{
    [Test]
    public async Task UsePortal_FromMirageToOverworld_DoesNotTrustAnExitInTheWrongCopy()
    {
        using var scope = TestDungeonWorld.InstallWorldManager();
        using var skills = new SingletonScope<SkillManager>(TestManagers.CreateSkillManager());
        using var main = TestDungeonWorld.CreateWorld(0, 0, 184);main.Template.Name = "main_world";main.Template.Id = 0;
        using var mirage = TestDungeonWorld.CreateWorld(1, 0, 260);mirage.Template.Name = "arche_mall_world";mirage.Template.Id = 14;
        var player = new Character(new UnitCustomModelParams()) { Id = 1001, ObjId = 9001, Name = "Testme" };
        Place(player, mirage);
        var portal = new Portal
        {
            ObjId = 9002, Hp = 1,
            // Deliberately reproduce the broken source-instance metadata from the incident.
            TeleportPosition = new Transform(null, null, 184, 1, 24029.8f, 8636f, 567.3f, 0f)
        };
        Place(portal, mirage);portal.LinkedPortal = new Portal();Place(portal.LinkedPortal, mirage);
        mirage.SetNpc(portal.ObjId, portal);
        var manager = new LandingSpy(main, mirage);
        manager.UsePortal(player, portal.ObjId);
        await Assert.That(ReferenceEquals(manager.DestinationWorld, main)).IsTrue();
        await Assert.That(manager.DestinationZone).IsEqualTo(184u);
        await Assert.That(TeleportLandingRules.Classify(false, mirage.Id, main.Id, false)).IsEqualTo(TeleportLandingKind.InstanceOther);
    }
    [Test]
    public async Task UnresolvableDestination_RefusesBeforeLookingAtTheInventory()
    {
        var manager = new LandingSpy(null, null);var player = new Character(new UnitCustomModelParams());
        // No inventory exists: touching reagent consumption here would throw instead of refusing.
        await Assert.That(manager.CanOpen(player, 99999)).IsFalse();
    }
    [Test]
    public async Task Resolver_PreservesSameCopyButDoesNotSelectAPrivateDungeon()
    {
        using var main = World("main_world", 0, 0);
        using var source = World("arche_mall_world", 14, 1);
        using var other = World("private_dungeon", 15, 2);
        other.DungeonInstance = (Dungeon)RuntimeHelpers.GetUninitializedObject(typeof(Dungeon));
        await Assert.That(ReferenceEquals(PortalDestinationRules.Resolve(source, main, source.Template, [main, source]), source)).IsTrue();
        await Assert.That(ReferenceEquals(PortalDestinationRules.Resolve(source, main, main.Template, [main, source]), main)).IsTrue();
        await Assert.That(PortalDestinationRules.Resolve(source, main, other.Template, [other])).IsNull();
    }
    [Test]
    public async Task Resolver_AllowsOnlyAnUnambiguousPublicSystemCopy()
    {
        using var main = World("main_world", 0, 0);
        using var system = World("arche_mall_world", 14, 1);
        using var duplicate = World("arche_mall_world", 14, 2);
        foreach (var world in new[] { system, duplicate })
        {
            world.DungeonInstance = (Dungeon)RuntimeHelpers.GetUninitializedObject(typeof(Dungeon));
            typeof(Dungeon).GetProperty(nameof(Dungeon.IsSystem))!.SetValue(world.DungeonInstance, true);
        }
        await Assert.That(ReferenceEquals(PortalDestinationRules.Resolve(main, main, system.Template, [system]), system)).IsTrue();
        await Assert.That(PortalDestinationRules.Resolve(main, main, system.Template, [system, duplicate])).IsNull();
    }
    private static WorldInstance World(string name, uint template, uint id) =>
        new(new WorldTemplate { Name = name, Id = template }, 0, true, id);
    private static void Place(GameObject obj, WorldInstance world)
    {
        obj.ParentWorld = world;obj.Transform.Local.SetPosition(100, 100, 0);obj.Transform.KeepZoneQuietly(260);
        obj.Region = new Region(world, 1, 1, 260);obj.Region.AddObject(obj);obj.IsVisible = true;
    }
    private sealed class LandingSpy(WorldInstance main, WorldInstance source)
        : PortalManager(Mock.Of<ILocalizationManager>().Object, Mock.Of<IWorldManager>().Object,
            Mock.Of<IZoneManager>().Object, Mock.Of<INpcManager>().Object, Mock.Of<IObjectIdManager>().Object, Mock.Of<ITaskManager>().Object)
    {
        public WorldInstance DestinationWorld;
        public uint DestinationZone;
        protected override WorldInstance ResolvePortalWorld(WorldInstance from, uint zone) =>
            PortalDestinationRules.Resolve(from, main, zone == 184 ? main?.Template : zone == 260 ? source?.Template : null, new[] { main, source }.OfType<WorldInstance>());
        protected override bool TryLandPortal(Character character, WorldInstance world, Transform destination)
        { DestinationWorld = world;DestinationZone = destination.ZoneId;return true; }
        public bool CanOpen(Character character, uint zone) => CheckCanOpenPortal(character, zone, 1);
    }
}
