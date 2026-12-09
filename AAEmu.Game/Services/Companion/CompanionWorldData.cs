using System.Text.Json;
using AAEmu.Commons.IO;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.GameData;
using Asgard.Companion;

namespace AAEmu.Game.Services.Companion;

public interface ICompanionWorldData
{
    CompanionAtlas Atlas();
    CompanionMapLive Live(uint accountId);
    string Image(string key);
    CompanionProject Project();
    CompanionResourceCatalog Resources() => null;
}

public sealed class CompanionWorldData(IWorldManager world) : ICompanionWorldData
{
    private static string Root => Path.Combine(FileManager.AppPath, "Data", "Companion");
    private readonly Lazy<CompanionResourceCatalog> _resources = new(() =>
        File.Exists(Path.Combine(Root,"resources.json")) ?
            JsonSerializer.Deserialize<CompanionResourceCatalog>(File.ReadAllText(Path.Combine(Root,"resources.json"))) : null);
    public CompanionResourceCatalog Resources() => _resources.Value;
    private readonly Lazy<CompanionMapCatalog> _catalog = new(() =>
        JsonSerializer.Deserialize<CompanionMapCatalog>(File.ReadAllText(Path.Combine(Root, "maps.json")))
            ?? throw new IOException("Map catalog missing"));
    private readonly Lazy<CompanionStreet[]> _streets = new(() => File.Exists(Path.Combine(Root,"streets.json")) ?
        JsonSerializer.Deserialize<CompanionStreet[]>(File.ReadAllText(Path.Combine(Root,"streets.json"))) ?? [] : []);
    public CompanionAtlas Atlas()
    {
        var routes = new List<CompanionRoute>();
        foreach (var id in _catalog.Value.TransferIds)
        {
            var t = TransferGameData.Instance.GetTransferTemplate(id);
            if (t is null || t.TransferRoads.Count == 0) continue;
            // These are the server's converted WORLD coordinates, including native zone offsets.
            foreach (var group in t.TransferRoads.Where(r => r.Pos.Count >= 2).GroupBy(r => r.Pos[0].WorldId))
            {
                var name = world.GetWorlds().FirstOrDefault(w => w.Template.Id == group.Key)?.Template.Name;
                if (name is null) continue;
                var segments = group.Select(r => r.Pos.Select(p => new CompanionPoint(p.X, p.Y)).ToArray()).ToArray();
                var kind = t.ModelId == 657 ? "Luftschiff" : t.ModelId == 654 ? "Kutsche" : "Transport";
                var first = segments[0][0];var last = segments[^1][^1];
                string Area(CompanionPoint p) => _catalog.Value.Maps.Where(m => m.World == name && m.Key.StartsWith('z') &&
                    p.X >= m.X && p.X <= m.X + m.Width && p.Y >= m.Y && p.Y <= m.Y + m.Height)
                    .OrderBy(m => m.Width * m.Height).FirstOrDefault()?.Name ?? $"Route {id}";
                var stops = group.SelectMany(r =>
                {
                    var path = t.TransferAllPaths.FirstOrDefault(p => p.PathName == r.Name);
                    var result = new List<CompanionPoint>();
                    if (path?.WaitTimeStart > 0 || t.WaitTime>0 || t.TransferAllPaths.Count == 1) result.Add(new(r.Pos[0].X, r.Pos[0].Y));
                    if (path?.WaitTimeEnd > 0 || t.WaitTime>0 || t.TransferAllPaths.Count == 1) result.Add(new(r.Pos[^1].X, r.Pos[^1].Y));
                    return result;
                }).Distinct().ToArray();
                // Match TransferSpawner's part order and Transfer.NextPoint's
                // cyclic transitions. Never join separate physical worlds.
                var connections=t.Cyclic&&group.Count()==t.TransferRoads.Count
                    ? CompanionRoutePlanner.CyclicConnections(segments) : [];
                routes.Add(new(id, $"{Area(first)} → {Area(last)}", kind, name, Math.Max(0.1, t.Velocity), segments, stops,t.Cyclic,Math.Max(120,t.WaitTime),connections));
            }
        }
        return new(_catalog.Value.Maps, routes.ToArray(),_streets.Value);
    }
    public CompanionMapLive Live(uint accountId)
    {
        var worlds = world.GetWorlds().ToDictionary(w => w.Id, w => w.Template.Name);
        var allowed = _catalog.Value.Maps.Select(m => m.World).ToHashSet();
        var markers = new List<CompanionMarker>();
        foreach (var c in world.GetAllCharacters())
        {
            if (!worlds.TryGetValue(c.Transform.InstanceId, out var name) || !allowed.Contains(name)) continue;
            var p = c.Transform.World.Position;
            markers.Add(new(c.Id, c.Name, "Spieler", name, c.Transform.InstanceId, p.X, p.Y, p.Z, c.AccountId == accountId));
        }
        foreach (var w in world.GetWorlds().Where(w => allowed.Contains(w.Template.Name)))
        foreach (var t in w.TransferManager?.GetTransfers() ?? [])
        {
            // The bounded passenger part would otherwise duplicate every vehicle marker.
            if (t.BondingObjId != 0) continue;
            var p = t.Transform.World.Position;
            markers.Add(new(t.ObjId, $"{(t.Template?.ModelId == 657 ? "Luftschiff" : "Transport")} {t.TemplateId}",
                "Transport", w.Template.Name, w.Id, p.X, p.Y, p.Z, false));
        }
        return new(DateTimeOffset.UtcNow, markers.ToArray());
    }
    public string Image(string key)
    {
        if (key is null || !_catalog.Value.Maps.Any(m => m.Key == key)) return null;
        var path = Path.Combine(Root, "Maps", key + ".png");
        return File.Exists(path) ? path : null;
    }
    public CompanionProject Project() => CompanionProjectStore.Read();
}
