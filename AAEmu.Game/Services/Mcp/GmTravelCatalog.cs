namespace AAEmu.Game.Services.Mcp;

public sealed record GmTravelPoint(float X, float Y, float Z, float Yaw = 0);
public sealed record GmTravelDestination(string Alias, string WorldName, uint ZoneKey, GmTravelPoint Point);

/// <summary>Terrain-derived proposals, not in-game approved spawn points.</summary>
public static class GmTravelCatalog
{
    public static IReadOnlyList<GmTravelDestination> Destinations { get; } = Array.AsReadOnly(new[]
    {
        new GmTravelDestination("DEV-RACE", "racing_test_world", 291, new(3712, 4608, 146.15f)),
        new GmTravelDestination("DEV-ANIMATION", "animation_world", 237, new(128, 128, 1101.95f)),
        new GmTravelDestination("DEV-INTERACTION", "interaction_world", 208, new(128, 1408, 163.45f)),
        new GmTravelDestination("DEV-OBJECTS", "interaction_world", 239, new(7552, 7936, 114)),
        new GmTravelDestination("DEV-LEVEL", "level_world", 263, new(256, 1408, 121.95f)),
        new GmTravelDestination("DEV-TUTORIAL", "level_world", 299, new(2688, 1536, 111.95f)),
        new GmTravelDestination("DEV-MIRROR-BACKUP", "backup_w_mirror_kingdom", 324, null),
        new GmTravelDestination("DEV-MAGIC-LAND", "instance_library_new", 359, new(3200, 128, 201.95f)),
        new GmTravelDestination("DEV-ARENA", "instance_arena_2on2", 386, new(1536, 2432, 257.95f))
    });

    public static GmTravelDestination Find(string alias) => Destinations.FirstOrDefault(d =>
        string.Equals(d.Alias, alias, StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException("Unknown travel alias. Call travel_destinations first.", nameof(alias));

    public static bool CanPrepare(string worldName, uint zoneKey) => Destinations.Any(d =>
        d.Point != null && d.WorldName == worldName && d.ZoneKey == zoneKey);

    public static void ValidatePoint(GmTravelPoint point)
    {
        if (point == null || !float.IsFinite(point.X) || !float.IsFinite(point.Y) ||
            !float.IsFinite(point.Z) || !float.IsFinite(point.Yaw) ||
            Math.Abs(point.X) > 1_000_000 || Math.Abs(point.Y) > 1_000_000 ||
            Math.Abs(point.Z) > 1_000_000 || Math.Abs(point.Yaw) > 100 ||
            point is { X: 0, Y: 0, Z: 0 })
            throw new ArgumentOutOfRangeException(nameof(point), "Invalid destination coordinates or rotation.");
    }
}
