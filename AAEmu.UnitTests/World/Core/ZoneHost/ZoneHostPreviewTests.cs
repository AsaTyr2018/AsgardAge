using AAEmu.Game.Models.Game.World;
using AAEmu.Game.Models.Game.World.Xml;
using AAEmu.World.Core.ZoneHost;
using AAEmu.World.Models;

namespace AAEmu.UnitTests.World.Core.ZoneHost;

public sealed class ZoneHostPreviewTests
{
    [Test]
    public async Task NativePreview_UsesXmlZoneNameAndRejectsUnknownKey()
    {
        var factory = new Factory();
        using var supervisor = new ZoneHostSupervisor(new ZoneHostConfig
        {
            Enabled = true, Executable = Path.Combine(Path.GetTempPath(), "AAEmu.ZoneHost.exe"),
            NativeDll = Path.Combine(Path.GetTempPath(), "zone_native.dll"), WorkingDirectory = Path.GetTempPath()
        }, factory, _ => true, _ => { });
        var template = new WorldTemplate { Name = "racing_test_world", XmlWorldZones = new() };
        template.XmlWorldZones[291] = new XmlWorldZone { Id = 291, Name = "racing_test" };
        using var world = new WorldInstance(template, 0, true, 77);
        await Assert.That(supervisor.TryStartPreview(world, 999)).IsFalse();
        await Assert.That(factory.Specs.Count).IsEqualTo(0);
        await Assert.That(supervisor.TryStartPreview(world, 291)).IsTrue();
        await Assert.That(factory.Specs.Single().Arguments).Contains("racing_test");
        await Assert.That(factory.Specs.Single().Arguments).DoesNotContain("racing_test_world");
    }

    private sealed class Factory : IZoneHostProcessFactory
    {
        public List<ZoneHostLaunchSpec> Specs { get; } = [];
        public IZoneHostProcess Start(ZoneHostLaunchSpec spec) { Specs.Add(spec); return new Process(); }
    }
    private sealed class Process : IZoneHostProcess
    {
        public int Id => 7;
        public bool HasExited => false;
        public bool WaitForExit(int milliseconds) => false;
        public void KillTree() { }
    }
}
