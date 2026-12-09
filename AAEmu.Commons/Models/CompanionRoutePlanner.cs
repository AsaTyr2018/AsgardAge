namespace Asgard.Companion;

public sealed record CompanionRouteLeg(string Mode, double Meters, double Seconds, CompanionPoint[] Points);
public sealed record CompanionRoutePlan(CompanionRouteLeg[] Legs, string Message = "")
{
    public double Meters => Legs.Sum(x => x.Meters);
    public double Seconds => Legs.Sum(x => x.Seconds);
}

/// <summary>Public transport graph. Foot connectors are explicitly straight-line estimates.</summary>
public static class CompanionRoutePlanner
{
    public static double Distance(CompanionPoint a, CompanionPoint b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
    public static CompanionPoint Project(CompanionMap m, CompanionPoint world) =>
        new((world.X - m.X) / m.Width, 1 - (world.Y - m.Y) / m.Height);
    public static CompanionPoint Unproject(CompanionMap m, double x, double y) =>
        new(m.X + x * m.Width, m.Y + (1 - y) * m.Height);

    /// <summary>
    /// Transfer.NextPoint targets the first vertex of the next native part,
    /// wrapping the last part to the first on cyclic transfers. These are
    /// explicit runtime transitions, not nearest-neighbor repairs to map data.
    /// Call only for a complete ordered transfer within a single physical world.
    /// </summary>
    public static CompanionPoint[][] CyclicConnections(CompanionPoint[][] segments)
    {
        if(segments.Length==0||segments.Any(s=>s.Length==0))return [];
        return segments.Select((s,i)=>new[]{s[^1],segments[(i+1)%segments.Length][0]})
            .Where(s=>Distance(s[0],s[1])>.001).ToArray();
    }

    public static CompanionRoutePlan Plan(string world, CompanionPoint start, CompanionPoint finish,
        IEnumerable<CompanionRoute> routes, bool useTransport, IEnumerable<CompanionStreet> streets = null) =>
        CompanionStreetPlanner.Plan(world,start,finish,streets ?? [],routes,useTransport);
}
