using System.Diagnostics;
using AAEmu.Game.Models.Game.World;
using AAEmu.World.Models;
using NLog;

namespace AAEmu.World.Core.ZoneHost;

/// <summary>Bounded native hosts for all catalogued main-world zones. Never evicts occupied zones.</summary>
public sealed class MainWorldZoneHostSupervisor : IDisposable
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();
    private readonly ZoneHostConfig _config;
    private readonly MainWorldZoneHostConfig _settings;
    private readonly IZoneHostProcessFactory _factory;
    private readonly Func<uint, bool> _loaded;
    private readonly Func<IReadOnlySet<uint>> _occupied;
    private readonly Action<string> _ensureDirectory;
    private readonly Func<DateTime> _now;
    private readonly object _gate = new();
    private readonly Dictionary<uint, string> _catalog = [];
    private readonly Dictionary<uint, Host> _hosts = [];
    private readonly Dictionary<uint, DateTime> _failedUntil = [];
    private bool _disposed;

    public MainWorldZoneHostSupervisor(ZoneHostConfig config, Func<uint, bool> loaded,
        Func<IReadOnlySet<uint>> occupied, IZoneHostProcessFactory factory = null,
        Action<string> ensureDirectory = null, Func<DateTime> now = null)
    {
        _config = config;
        _settings = config.MainWorld;
        _loaded = loaded;
        _occupied = occupied;
        _factory = factory ?? ZoneHostSupervisor.CreateProcessFactory();
        _ensureDirectory = ensureDirectory ?? (path => Directory.CreateDirectory(path));
        _now = now ?? (() => DateTime.UtcNow);
    }

    public void Configure(IEnumerable<(uint Id, string Name)> zones)
    {
        lock (_gate)
        {
            if (_settings.MaxActiveHosts is < 1 or > 32 || _settings.RequestHoldSeconds < 1 ||
                _settings.IdleUnloadSeconds < 1)
                throw new InvalidOperationException("Invalid main-world host budget or retention");
            foreach (var (id, name) in zones)
            {
                if (id == 0 || string.IsNullOrWhiteSpace(name) || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_') ||
                    _settings.PortBase + (long)id is < 1024 or > 65535)
                    throw new InvalidOperationException($"Invalid main-world zone {id}");
                if (!_catalog.TryAdd(id, name))
                    throw new InvalidOperationException($"Duplicate main-world zone {id}");
            }
        }
    }

    public bool Request(uint zoneId)
    {
        lock (_gate)
        {
            if (_disposed || !_config.Enabled || !_settings.Enabled || !_catalog.TryGetValue(zoneId, out var name))
                return false;
            RemoveExited();
            var now = _now();
            if (_hosts.TryGetValue(zoneId, out var existing))
            {
                existing.LastTouch = now;
                return true;
            }
            // External hosts are observed but never killed by this supervisor.
            if (_loaded(zoneId)) return true;
            if (_failedUntil.TryGetValue(zoneId, out var retryAt) && now < retryAt) return false;
            if (_hosts.Count >= _settings.MaxActiveHosts)
            {
                var occupied = _occupied();
                var victim = _hosts.Where(x => _loaded(x.Key) && !occupied.Contains(x.Key) &&
                    now - x.Value.LastTouch >= TimeSpan.FromSeconds(_settings.RequestHoldSeconds))
                    .OrderBy(x => x.Value.LastTouch).Select(x => (uint?)x.Key).FirstOrDefault();
                if (victim == null) return false;
                Stop(victim.Value);
            }
            try
            {
                var directory = Path.Combine(_config.RuntimeLogRoot, "MainWorld", zoneId.ToString());
                _ensureDirectory(directory);
                var spec = ZoneHostCommandLine.Build(_config, name, 0, checked(_settings.PortBase + (int)zoneId),
                    directory, $"{name}-{now:yyyyMMdd-HHmmss}.log");
                var process = _factory.Start(spec);
                if (process.WaitForExit(300))
                    throw new InvalidOperationException("Native zone host exited during startup");
                _hosts.Add(zoneId, new Host(process, now));
                _failedUntil.Remove(zoneId);
                Log.Info("Main-world host starting zone={0} map={1} pid={2}; managed={3}/{4}",
                    zoneId, name, process.Id, _hosts.Count, _settings.MaxActiveHosts);
                return true;
            }
            catch (Exception ex)
            {
                _failedUntil[zoneId] = now.AddSeconds(30);
                Log.Error(ex, "Main-world host could not start zone={0} map={1}", zoneId, name);
                return false;
            }
        }
    }

    public bool EnsureLoaded(uint zoneId)
    {
        if (!Request(zoneId)) return false;
        var wait = Stopwatch.StartNew();
        var timeout = TimeSpan.FromSeconds(Math.Clamp(_config.ReadyTimeoutSeconds, 1, 120));
        while (wait.Elapsed < timeout)
        {
            if (_loaded(zoneId)) return true;
            lock (_gate)
                if (_disposed || !_hosts.TryGetValue(zoneId, out var host) || host.Process.HasExited) return false;
            Thread.Sleep(100);
        }
        Log.Warn("Main-world zone {0} did not reach ZoneLoaded within {1}s", zoneId, timeout.TotalSeconds);
        return false;
    }

    /// <summary>Speculative neighbours never compete with a zone that is still starting.</summary>
    public bool RequestBackground(uint zoneId)
    {
        lock (_gate)
        {
            RemoveExited();
            if (_hosts.Keys.Any(id => !_loaded(id)) || _occupied().Any(id => !_loaded(id)))
                return false;
            return Request(zoneId);
        }
    }

    public void CullIdle()
    {
        lock (_gate)
        {
            RemoveExited();
            var occupied = _occupied();
            var now = _now();
            foreach (var id in _hosts.Where(x => _loaded(x.Key) && !occupied.Contains(x.Key) && now - x.Value.LastTouch >=
                TimeSpan.FromSeconds(Math.Max(_settings.IdleUnloadSeconds, _settings.RequestHoldSeconds))).Select(x => x.Key).ToArray())
                Stop(id);
        }
    }

    public IReadOnlyList<WorldZoneDemandSnapshot> Snapshot()
    {
        lock (_gate)
        {
            RemoveExited();
            return _catalog.OrderBy(x => x.Key).Select(x => new WorldZoneDemandSnapshot(x.Key, x.Value,
                _loaded(x.Key) ? "loaded" : _hosts.ContainsKey(x.Key) ? "starting" :
                _failedUntil.TryGetValue(x.Key, out var until) && until > _now() ? "retry_backoff" : "available_on_demand",
                _hosts.TryGetValue(x.Key, out var host) ? host.Process.Id : 0)).ToArray();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            foreach (var id in _hosts.Keys.ToArray()) Stop(id);
        }
    }

    private void RemoveExited()
    {
        foreach (var id in _hosts.Where(x => x.Value.Process.HasExited ||
            (!_loaded(x.Key) && _now() - x.Value.Started > TimeSpan.FromSeconds(Math.Clamp(_config.ReadyTimeoutSeconds, 1, 120) + 60)))
            .Select(x => x.Key).ToArray())
        {
            if (!_hosts[id].Process.HasExited) _hosts[id].Process.KillTree();
            _hosts.Remove(id);
            _failedUntil[id] = _now().AddSeconds(30);
        }
    }

    private void Stop(uint id)
    {
        if (!_hosts.TryGetValue(id, out var host)) return;
        host.Process.KillTree();
        _hosts.Remove(id);
        Log.Info("Idle main-world host stopped zone={0}", id);
    }

    private sealed class Host(IZoneHostProcess process, DateTime lastTouch)
    {
        public IZoneHostProcess Process { get; } = process;
        public DateTime Started { get; } = lastTouch;
        public DateTime LastTouch { get; set; } = lastTouch;
    }
}
