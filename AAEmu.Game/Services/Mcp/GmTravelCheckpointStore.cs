using System.Text.Json;

namespace AAEmu.Game.Services.Mcp;

public sealed record GmTravelCheckpoint(uint CharacterId, string WorldName, uint InstanceId,
    uint ZoneKey, GmTravelPoint Point, DateTime CapturedUtc);

/// <summary>Runtime-only recovery positions, never part of a public source or release package.</summary>
public sealed class GmTravelCheckpointStore(string path)
{
    private readonly object _gate = new();
    private Dictionary<uint, GmTravelCheckpoint> _points;

    private Dictionary<uint, GmTravelCheckpoint> Read()
    {
        if (_points != null) return _points;
        var points = File.Exists(path)
            ? JsonSerializer.Deserialize<Dictionary<uint, GmTravelCheckpoint>>(File.ReadAllText(path))
                ?? throw new IOException("Invalid travel checkpoint file.")
            : [];
        if (points.Count > 200) throw new IOException("Travel checkpoint limit exceeded.");
        foreach (var (id, point) in points)
        {
            if (point == null || id == 0 || point.CharacterId != id || string.IsNullOrWhiteSpace(point.WorldName))
                throw new IOException("Invalid travel checkpoint identity.");
            GmTravelCatalog.ValidatePoint(point.Point);
        }
        return _points = points;
    }

    public GmTravelCheckpoint Get(uint characterId)
    {
        lock (_gate) return Read().GetValueOrDefault(characterId);
    }

    public GmTravelCheckpoint Save(GmTravelCheckpoint point, bool replace)
    {
        GmTravelCatalog.ValidatePoint(point.Point);
        if (point.CharacterId == 0 || string.IsNullOrWhiteSpace(point.WorldName))
            throw new ArgumentException("A character and source world are required.");
        lock (_gate)
        {
            var existing = Read();
            if (!replace && existing.TryGetValue(point.CharacterId, out var previous)) return previous;
            var next = new Dictionary<uint, GmTravelCheckpoint>(existing) { [point.CharacterId] = point };
            if (next.Count > 200) throw new InvalidOperationException("Travel checkpoint limit reached.");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var temporary = path + ".tmp";
            try
            {
                File.WriteAllText(temporary, JsonSerializer.Serialize(next));
                File.Move(temporary, path, overwrite: true);
                _points = next;
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            return point;
        }
    }
}
