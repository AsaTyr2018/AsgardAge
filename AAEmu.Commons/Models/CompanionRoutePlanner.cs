namespace Asgard.Companion;

public sealed record CompanionRouteLeg(string Mode, double Meters, double Seconds, CompanionPoint[] Points);
public sealed record CompanionRoutePlan(CompanionRouteLeg[] Legs)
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

    public static CompanionRoutePlan Plan(string world, CompanionPoint start, CompanionPoint finish,
        IEnumerable<CompanionRoute> routes, bool useTransport)
    {
        if (!double.IsFinite(start.X + start.Y + finish.X + finish.Y)) throw new ArgumentException("Invalid coordinates");
        var points = new List<CompanionPoint> { start, finish };
        var edges = new List<(int A, int B, CompanionRouteLeg Leg)>();
        var boardable = new HashSet<int> { 0, 1 };
        int Node(CompanionPoint p)
        {
            var i = points.FindIndex(x => Distance(x, p) < 1);
            if (i >= 0) return i;points.Add(p);return points.Count - 1;
        }
        void Link(int a, int b, string mode, double speed, CompanionPoint[] path)
        {
            var length = path.Zip(path.Skip(1), Distance).Sum();
            if (length <= 0) return;
            var leg = new CompanionRouteLeg(mode, length, length / speed, path);
            edges.Add((a, b, leg));edges.Add((b, a, leg with { Points = path.Reverse().ToArray() }));
        }
        if (useTransport)
        foreach (var route in routes.Where(r => r.World == world && r.Speed > 0))
        {
            foreach (var segment in route.Segments.Where(s => s.Length >= 2))
                Link(Node(segment[0]), Node(segment[^1]), $"{route.Kind} · {route.Name}", route.Speed, segment);
            foreach (var stop in route.Stops ?? []) boardable.Add(Node(stop));
        }
        var count = points.Count;
        for (var a = 0; a < count; a++)
        for (var b = a + 1; b < count; b++)
        {
            if (!boardable.Contains(a) || !boardable.Contains(b)) continue;
            var distance = Distance(points[a], points[b]);
            if (a <= 1 || b <= 1 || distance <= 300)
                Link(a, b, "Zu Fuß · Luftlinie", 5, [points[a], points[b]]);
        }
        var costs = Enumerable.Repeat(double.PositiveInfinity, count).ToArray();costs[0] = 0;
        var previous = new (int Node, CompanionRouteLeg Leg)?[count];
        var queue = new PriorityQueue<int, double>();queue.Enqueue(0, 0);
        while (queue.TryDequeue(out var node, out var cost))
        {
            if (cost > costs[node]) continue;if (node == 1) break;
            foreach (var edge in edges.Where(e => e.A == node))
            {
                var next = cost + edge.Leg.Seconds;
                if (next >= costs[edge.B]) continue;
                costs[edge.B] = next;previous[edge.B] = (node, edge.Leg);queue.Enqueue(edge.B, next);
            }
        }
        var legs = new List<CompanionRouteLeg>();
        for (var node = 1; previous[node] is { } p; node = p.Node) legs.Add(p.Leg);
        legs.Reverse();return new(legs.ToArray());
    }
}
