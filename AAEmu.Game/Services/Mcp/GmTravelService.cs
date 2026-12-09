using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Indun;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Teleport;
using AAEmu.Game.Models.Game.World;

namespace AAEmu.Game.Services.Mcp;

public interface IGmTravelRuntime
{
    bool IsReady(uint zoneKey, uint instanceId);
    bool Start(WorldInstance world, uint zoneKey);
    bool RequestMain(uint zoneKey);
    void PrepareContent(WorldInstance world);
    void Remove(WorldInstance world);
    bool Land(Character character, WorldInstance world, uint zoneKey, GmTravelPoint point);
}

public sealed class GmTravelRuntime : IGmTravelRuntime
{
    public bool IsReady(uint zoneKey, uint instanceId) => !WorldIntegration.ZoneAuthority ||
        WorldIntegration.IsZoneInstanceLoaded?.Invoke(zoneKey, instanceId) == true;
    public bool Start(WorldInstance world, uint zoneKey) => !WorldIntegration.ZoneAuthority ||
        WorldIntegration.TryStartPreviewZoneHost?.Invoke(world, zoneKey) == true;
    public bool RequestMain(uint zoneKey) => WorldIntegration.RequestMainWorldZone?.Invoke(zoneKey) == true;
    public void PrepareContent(WorldInstance world) => DungeonLoaderTask.EnsureDungeonContentSpawned(world);
    public void Remove(WorldInstance world)
    {
        WorldIntegration.StopInstanceZoneHost?.Invoke(world.Id);
        WorldManager.Instance.RemoveWorld(world.Id);
        world.Dispose();
    }
    public bool Land(Character character, WorldInstance world, uint zoneKey, GmTravelPoint point)
    {
        // Check the exact copy, not a loaded host for the same key in another instance.
        if (!IsReady(zoneKey, world.Id)) return false;
        return SkillTeleportLanding.TryApplyToWorld(character, world, zoneKey,
            point.X, point.Y, point.Z, point.Yaw, TeleportReason.Gm);
    }
}

/// <summary>One explicitly prepared developer world, durable return points and no delayed player moves.</summary>
public sealed class GmTravelService
{
    private readonly IWorldManager _world;
    private readonly IGmTravelRuntime _runtime;
    private readonly GmTravelCheckpointStore _store;
    private readonly Func<DateTime> _utcNow;
    private readonly object _gate = new();
    private WorldInstance _preview;
    private uint _previewZoneKey;
    private DateTime _startedUtc;
    private bool _contentReady;
    private string _failure;

    public GmTravelService(IWorldManager world, IGmTravelRuntime runtime = null,
        GmTravelCheckpointStore store = null, Func<DateTime> utcNow = null)
    {
        _world = world;
        _runtime = runtime ?? new GmTravelRuntime();
        _store = store ?? new GmTravelCheckpointStore(Path.Combine(AppContext.BaseDirectory, "Data", "GmTravel", "returns.json"));
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    public object Destinations()
    {
        lock (_gate) return GmTravelCatalog.Destinations.Select(d => new
        {
            d.Alias, d.WorldName, d.ZoneKey, d.Point,
            terrainOnly = true, inGameVerified = false,
            available = d.Point != null && _world.GetWorldTemplateByName(d.WorldName)?.ZoneKeys.Contains(d.ZoneKey) == true,
            instanceId = _preview?.Template.Name == d.WorldName && _previewZoneKey == d.ZoneKey ? (uint?)_preview.Id : null,
            ready = _preview?.Template.Name == d.WorldName && _previewZoneKey == d.ZoneKey && _contentReady && _failure == null &&
                !_preview.IsDisposed && _runtime.IsReady(d.ZoneKey, _preview.Id),
            state = _preview?.Template.Name != d.WorldName ? "not_prepared" : _failure != null ? "failed" : _contentReady ? "content_ready" : "loading",
            failure = _preview?.Template.Name == d.WorldName ? _failure : null
        }).ToArray();
    }

    public object Prepare(string alias)
    {
        var d = GmTravelCatalog.Find(alias);
        if (d.Point == null) throw new InvalidOperationException("No terrain candidate; this destination is held back.");
        lock (_gate) return PrepareCore(d.WorldName, d.ZoneKey);
    }

    private object PrepareCore(string worldName, uint zoneKey)
    {
        if (!GmTravelCatalog.CanPrepare(worldName, zoneKey))
            throw new InvalidOperationException("Only catalogued developer destinations can create a preview world.");
        var template = _world.GetWorldTemplateByName(worldName)
            ?? throw new InvalidOperationException("World template is not installed.");
        if (!template.ZoneKeys.Contains(zoneKey)) throw new InvalidOperationException("Zone does not belong to this world.");
        if (_preview != null && (_preview.Template.Name != worldName || _previewZoneKey != zoneKey))
            throw new InvalidOperationException("One developer zone at a time. Return players and call travel_unload first.");
        if (_preview == null)
        {
            if (_world.GetWorlds().Any(w => !w.IsDisposed && w.Template.Name == worldName))
                throw new InvalidOperationException("A non-preview copy already exists; it will not be adopted or unloaded.");
            _preview = _world.CreateWorldInstance(template, 0);
            _preview.IsGmTravelPreview = true;
            _previewZoneKey = zoneKey;
            _startedUtc = _utcNow();
            _contentReady = false;
            _failure = null;
            try
            {
                if (!_runtime.Start(_preview, zoneKey)) throw new InvalidOperationException("Native host did not start.");
            }
            catch
            {
                _runtime.Remove(_preview);
                _preview = null;
                throw;
            }
        }
        if (_failure == null && _runtime.IsReady(zoneKey, _preview.Id) && !_contentReady)
        {
            try { _runtime.PrepareContent(_preview); _contentReady = true; }
            catch (Exception ex) { _failure = "Content preparation failed: " + ex.GetType().Name; }
        }
        if (_failure == null && !_runtime.IsReady(zoneKey, _preview.Id) &&
            _utcNow() - _startedUtc > TimeSpan.FromSeconds(Math.Clamp(WorldIntegration.ZoneHostReadyTimeoutSeconds, 10, 300)))
            _failure = "Native host readiness timed out. Call travel_unload before retrying.";
        return new { worldName, zoneKey, instanceId = _preview.Id,
            ready = _failure == null && _contentReady && _runtime.IsReady(zoneKey, _preview.Id),
            state = _failure != null ? "failed" : _contentReady ? "content_ready" : "loading", failure = _failure,
            playerMoved = false, note = "Poll travel_prepare; no player movement is queued." };
    }

    public GmTravelCheckpoint Checkpoint(Character character, bool replace = false)
    {
        lock (_gate)
        {
            var existing = _store.Get(character.Id);
            if (existing != null && !replace) return existing;
            var source = character.ParentWorld ?? throw new InvalidOperationException("Character has no world.");
            if (source.IsDisposed || source == _preview)
                throw new InvalidOperationException("Cannot replace the return point from inside a developer preview.");
            if (character.DisabledSetPosition) throw new InvalidOperationException("Wait for the current client movement/load acknowledgement.");
            var p = character.Transform.World.Position;
            return _store.Save(new(character.Id, source.Template.Name, source.Id, character.Transform.ZoneId,
                new(p.X, p.Y, p.Z, character.Transform.World.Rotation.Z), _utcNow()), replace);
        }
    }

    public object Travel(Character character, string alias)
    {
        var d = GmTravelCatalog.Find(alias);
        if (d.Point == null) throw new InvalidOperationException("Destination has no approved terrain candidate.");
        return Teleport(character, d.WorldName, d.ZoneKey, d.Point);
    }

    public object Teleport(Character character, string worldName, uint zoneKey, GmTravelPoint point, bool rememberReturn = true)
    {
        GmTravelCatalog.ValidatePoint(point);
        lock (_gate)
        {
            if (character.DisabledSetPosition) throw new InvalidOperationException("Wait for the current client movement/load acknowledgement.");
            var template = _world.GetWorldTemplateByName(worldName) ?? throw new InvalidOperationException("World template not found.");
            if (!template.ZoneKeys.Contains(zoneKey) || _world.GetZoneId(template, point.X, point.Y) != zoneKey)
                throw new InvalidOperationException("Coordinates do not resolve to the requested zone in this world.");
            var destination = ResolveWorld(worldName, zoneKey);
            if (destination != null && destination == _preview && _previewZoneKey != zoneKey)
                throw new InvalidOperationException("This preview hosts another zone. Return players and unload it first.");
            if (destination == null) return PrepareCore(worldName, zoneKey);
            if (_world.GetZoneId(destination.Template, point.X, point.Y) != zoneKey)
                throw new InvalidOperationException("Coordinates do not resolve to the requested zone in this world.");
            if (destination == _preview && (!_contentReady || _failure != null)) return PrepareCore(worldName, zoneKey);
            if (!_runtime.IsReady(zoneKey, destination.Id))
            {
                var requested = destination == _world.MainWorld && _runtime.RequestMain(zoneKey);
                return new { ready = false, requested, playerMoved = false, worldName, zoneKey, instanceId = destination.Id };
            }
            if (rememberReturn) Checkpoint(character);
            if (!_runtime.Land(character, destination, zoneKey, point))
                throw new InvalidOperationException("Destination rejected the teleport; return checkpoint is preserved.");
            return new { requested = true, playerMoved = true, worldName, zoneKey, instanceId = destination.Id,
                point, clientAcknowledgementPending = true, saved = false,
                note = destination.DungeonInstance != null ? "Public system worlds use their normal instance-entry spawn." : "Confirm character_details and client arrival." };
        }
    }

    private WorldInstance ResolveWorld(string name, uint zoneKey)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 80 || name.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch != '_'))
            throw new ArgumentException("Use an exact installed world name.", nameof(name));
        var template = _world.GetWorldTemplateByName(name) ?? throw new InvalidOperationException("World template not found.");
        if (!template.ZoneKeys.Contains(zoneKey)) throw new InvalidOperationException("Zone does not belong to this world.");
        var matches = _world.GetWorlds().Where(w => !w.IsDisposed && w.Template == template &&
            (w.DungeonInstance == null || w.DungeonInstance.IsSystem)).ToArray();
        if (matches.Length > 1) throw new InvalidOperationException("World has multiple public copies; refusing an ambiguous destination.");
        return matches.SingleOrDefault();
    }

    public object Return(Character character)
    {
        lock (_gate)
        {
            var checkpoint = _store.Get(character.Id) ?? throw new InvalidOperationException("No return checkpoint exists.");
            var original = _world.GetWorld(checkpoint.InstanceId);
            if (original == null || original.IsDisposed || original.Template.Name != checkpoint.WorldName)
                throw new InvalidOperationException("Original world copy no longer exists; checkpoint preserved for manual recovery.");
            var resolved = ResolveWorld(checkpoint.WorldName, checkpoint.ZoneKey);
            if (resolved != original) throw new InvalidOperationException("Original copy is no longer an unambiguous public world.");
            return Teleport(character, checkpoint.WorldName, checkpoint.ZoneKey, checkpoint.Point, rememberReturn: false);
        }
    }

    public object Unload()
    {
        lock (_gate)
        {
            if (_preview == null) return new { unloaded = false, note = "No developer preview is prepared." };
            if (_world.GetAllCharacters().Any(c => c.ParentWorld == _preview || c.Transform.InstanceId == _preview.Id) ||
                _preview.GetCharacterCount() > 0)
                throw new InvalidOperationException("Developer world is occupied or a player is entering it. Return players first.");
            var id = _preview.Id;
            _runtime.Remove(_preview);
            _preview = null; _failure = null; _contentReady = false;
            return new { unloaded = true, instanceId = id };
        }
    }
}
