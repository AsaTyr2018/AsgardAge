namespace Asgard.Companion;

public static class CompanionMapNavigation
{
    public static bool Contains(CompanionMap map, CompanionPoint point) => point.X >= map.X &&
        point.X <= map.X + map.Width && point.Y >= map.Y && point.Y <= map.Y + map.Height;

    public static CompanionMap[] Children(IEnumerable<CompanionMap> maps, CompanionMap parent) => maps
        .Where(m => m.Parent == parent.Key && m.World == parent.World).ToArray();

    // Continent rectangles overlap. Prefer the child with the most specific known
    // descendant at the clicked position, rather than choosing an arbitrary rectangle.
    public static CompanionMap Detail(CompanionMap[] maps, CompanionMap parent, CompanionPoint point)
    {
        double Score(CompanionMap m, HashSet<string> visited)
        {
            if (!visited.Add(m.Key)) return double.PositiveInfinity;
            var own = Contains(m, point) ? m.Width * m.Height : double.PositiveInfinity;
            foreach (var child in Children(maps, m)) own = Math.Min(own, Score(child, visited));
            return own;
        }
        return Children(maps, parent).Select(m => (Map: m, Score: Score(m, [])))
            .Where(x => double.IsFinite(x.Score)).OrderBy(x => x.Score).ThenBy(x => x.Map.Key)
            .Select(x => x.Map).FirstOrDefault();
    }
    public static CompanionMap[] Breadcrumb(CompanionMap[] maps, CompanionMap map)
    {
        var result = new List<CompanionMap>();var seen = new HashSet<string>();
        while (map is not null && seen.Add(map.Key))
        { result.Add(map);map = maps.FirstOrDefault(m => m.Key == map.Parent && m.World == map.World); }
        result.Reverse();return result.ToArray();
    }
}
