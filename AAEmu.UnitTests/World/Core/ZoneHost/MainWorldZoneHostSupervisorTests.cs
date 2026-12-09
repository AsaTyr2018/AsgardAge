using AAEmu.World.Core.ZoneHost;
using AAEmu.World.Models;

namespace AAEmu.UnitTests.World.Core.ZoneHost;

public sealed class MainWorldZoneHostSupervisorTests
{
    private static ZoneHostConfig Config(int limit = 2) => new()
    {
        Enabled = true, Executable = "zone.exe", NativeDll = "native.dll", WorkingDirectory = ".",
        RuntimeLogRoot = "test-zone-logs", ReadyTimeoutSeconds = 1,
        MainWorld = new() { Enabled = true, MaxActiveHosts = limit, RequestHoldSeconds = 30, IdleUnloadSeconds = 60 }
    };

    [Test]
    public async Task RepeatedConcurrentRequest_StartsOneHostWithExactZoneAndInstanceZero()
    {
        var factory = new Factory();
        using var hosts = new MainWorldZoneHostSupervisor(Config(), _ => false, () => new HashSet<uint>(), factory, _ => { });
        hosts.Configure([(282, "o_shining_shore_1")]);
        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => hosts.Request(282))));
        await Assert.That(factory.Started.Count).IsEqualTo(1);
        await Assert.That(factory.Started[0].Arguments).Contains("o_shining_shore_1");
        await Assert.That(factory.Started[0].Arguments).Contains("61282");
        await Assert.That(factory.Started[0].Arguments).Contains("0");
        await Assert.That(hosts.Snapshot()[0].State).IsEqualTo("starting");
    }

    [Test]
    public async Task FullBudget_NeverEvictsOccupiedZoneAndCanLaterReuseIdleSlot()
    {
        var factory = new Factory();
        var now = DateTime.UtcNow;
        var occupied = new HashSet<uint> { 129 };
        var loaded = new HashSet<uint>();
        using var hosts = new MainWorldZoneHostSupervisor(Config(1), loaded.Contains, () => occupied, factory, _ => { }, () => now);
        hosts.Configure([(129, "w_gweonid_forest_1"), (282, "o_shining_shore_1")]);
        hosts.Request(129);
        loaded.Add(129);
        now = now.AddMinutes(2);
        await Assert.That(hosts.Request(282)).IsFalse();
        hosts.CullIdle();
        await Assert.That(factory.Processes[0].Killed).IsFalse();
        occupied.Clear();
        await Assert.That(hosts.Request(282)).IsTrue();
        await Assert.That(factory.Processes[0].Killed).IsTrue();
        await Assert.That(factory.Started.Count).IsEqualTo(2);
    }

    [Test]
    public async Task RecentRequestsAreHeldAndIdleCullPreservesOccupiedProcesses()
    {
        var factory = new Factory();var now = DateTime.UtcNow;var occupied = new HashSet<uint>();var loaded = new HashSet<uint>();
        using var hosts = new MainWorldZoneHostSupervisor(Config(1), loaded.Contains, () => occupied, factory, _ => { }, () => now);
        hosts.Configure([(129, "a"), (282, "b")]);
        hosts.Request(129);
        loaded.Add(129);
        await Assert.That(hosts.Request(282)).IsFalse();
        now = now.AddSeconds(61);occupied.Add(129);hosts.CullIdle();
        await Assert.That(factory.Processes[0].Killed).IsFalse();
        occupied.Clear();hosts.CullIdle();
        await Assert.That(factory.Processes[0].Killed).IsTrue();
    }

    [Test]
    public async Task UnknownZonesAreRefusedAndExternalHostsAreNeverOwnedOrStopped()
    {
        var factory = new Factory();
        using (var hosts = new MainWorldZoneHostSupervisor(Config(), id => id == 129, () => new HashSet<uint>(), factory, _ => { }))
        {
            hosts.Configure([(129, "a")]);
            await Assert.That(hosts.Request(999)).IsFalse();
            await Assert.That(hosts.EnsureLoaded(129)).IsTrue();
            await Assert.That(hosts.Snapshot()[0].State).IsEqualTo("loaded");
        }
        await Assert.That(factory.Started).IsEmpty();
    }

    [Test]
    public async Task ExitedHostUsesBackoffThenCanRestart()
    {
        var factory = new Factory();var now = DateTime.UtcNow;
        using var hosts = new MainWorldZoneHostSupervisor(Config(), _ => false, () => new HashSet<uint>(), factory, _ => { }, () => now);
        hosts.Configure([(129, "a")]);hosts.Request(129);factory.Processes[0].Exited = true;
        await Assert.That(hosts.Request(129)).IsFalse();
        await Assert.That(hosts.Snapshot()[0].State).IsEqualTo("retry_backoff");
        now = now.AddSeconds(31);
        await Assert.That(hosts.Request(129)).IsTrue();
        await Assert.That(factory.Started.Count).IsEqualTo(2);
    }

    [Test]
    public async Task FeatureOffDoesNotLaunchAndDisposalStopsOnlyManagedHosts()
    {
        var factory = new Factory();var config = Config();config.MainWorld.Enabled = false;
        var hosts = new MainWorldZoneHostSupervisor(config, _ => false, () => new HashSet<uint>(), factory, _ => { });
        hosts.Configure([(129, "a")]);
        await Assert.That(hosts.Request(129)).IsFalse();
        config.MainWorld.Enabled = true;hosts.Request(129);hosts.Dispose();
        await Assert.That(factory.Processes[0].Killed).IsTrue();
        await Assert.That(hosts.Request(129)).IsFalse();
    }

    [Test]
    public async Task StartingHostIsNotEvictedAndStuckStartupIsStoppedWithBackoff()
    {
        var factory = new Factory();var now = DateTime.UtcNow;
        using var hosts = new MainWorldZoneHostSupervisor(Config(1), _ => false, () => new HashSet<uint>(), factory, _ => { }, () => now);
        hosts.Configure([(129, "a"), (282, "b")]);hosts.Request(129);
        now = now.AddSeconds(40);
        await Assert.That(hosts.Request(282)).IsFalse();
        await Assert.That(factory.Processes[0].Killed).IsFalse();
        now = now.AddSeconds(22);
        hosts.CullIdle();
        await Assert.That(factory.Processes[0].Killed).IsTrue();
        await Assert.That(hosts.Snapshot()[0].State).IsEqualTo("retry_backoff");
        await Assert.That(hosts.Request(282)).IsTrue();
    }

    [Test]
    public async Task BackgroundPrefetch_WaitsForPrimaryAndStartsNeighboursOneAtATime()
    {
        var factory = new Factory(); var loaded = new HashSet<uint>();
        using var hosts = new MainWorldZoneHostSupervisor(Config(4), loaded.Contains,
            () => new HashSet<uint> { 196 }, factory, _ => { });
        hosts.Configure([(196, "primary"), (153, "neighbour_a"), (173, "neighbour_b")]);
        hosts.Request(196);
        await Assert.That(hosts.RequestBackground(153)).IsFalse();
        await Assert.That(factory.Started.Count).IsEqualTo(1);
        loaded.Add(196);
        await Assert.That(hosts.RequestBackground(153)).IsTrue();
        await Assert.That(hosts.RequestBackground(173)).IsFalse();
        loaded.Add(153);
        await Assert.That(hosts.RequestBackground(173)).IsTrue();
        await Assert.That(factory.Started.Count).IsEqualTo(3);
    }

    [Test]
    public async Task NewPrimaryRequest_IsNeverBlockedByBackgroundStartup()
    {
        var factory = new Factory(); var loaded = new HashSet<uint>();
        using var hosts = new MainWorldZoneHostSupervisor(Config(4), loaded.Contains,
            () => new HashSet<uint>(), factory, _ => { });
        hosts.Configure([(196, "primary"), (153, "neighbour"), (207, "new_primary")]);
        hosts.Request(196); loaded.Add(196); hosts.RequestBackground(153);
        await Assert.That(hosts.Request(207)).IsTrue();
        await Assert.That(factory.Started.Count).IsEqualTo(3);
    }

    private sealed class Factory : IZoneHostProcessFactory
    {
        public List<ZoneHostLaunchSpec> Started { get; } = [];
        public List<HostProcess> Processes { get; } = [];
        public IZoneHostProcess Start(ZoneHostLaunchSpec spec)
        {
            Started.Add(spec);var process = new HostProcess(Started.Count);Processes.Add(process);return process;
        }
    }
    private sealed class HostProcess(int id) : IZoneHostProcess
    {
        public int Id => id;
        public bool Exited { get; set; }
        public bool Killed { get; private set; }
        public bool HasExited => Exited || Killed;
        public bool WaitForExit(int milliseconds) => HasExited;
        public void KillTree() => Killed = true;
    }
}
