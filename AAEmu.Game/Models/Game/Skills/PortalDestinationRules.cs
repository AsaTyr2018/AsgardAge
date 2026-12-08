using AAEmu.Game.Models.Game.World;

namespace AAEmu.Game.Models.Game.Skills;

/// <summary>Book destinations belong to the zone's world, never implicitly to the portal caster's copy.</summary>
public static class PortalDestinationRules
{
    public static WorldInstance Resolve(WorldInstance source, WorldInstance main, WorldTemplate target,
        IEnumerable<WorldInstance> worlds)
    {
        if (target is null) return null;
        static bool Same(WorldTemplate a, WorldTemplate b) => a is not null && b is not null &&
            (ReferenceEquals(a, b) || (a.Id == b.Id && !string.IsNullOrEmpty(a.Name) && a.Name == b.Name));
        if (Same(main?.Template, target)) return main;
        if (Same(source?.Template, target)) return source;
        // Public system copies such as Mirage are eligible. Never pick somebody else's private dungeon.
        var candidates = (worlds ?? []).Where(w => Same(w.Template, target) && w.DungeonInstance?.IsSystem == true).Take(2).ToArray();
        return candidates.Length == 1 ? candidates[0] : null;
    }
}
