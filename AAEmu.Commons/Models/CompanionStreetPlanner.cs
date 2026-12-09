namespace Asgard.Companion;

/// <summary>Routes on native cartographic roads. Only short access links may leave the road graph.</summary>
public static class CompanionStreetPlanner
{
    private sealed record Edge(int To, string Mode, double Meters, double Seconds, bool Transit, CompanionPoint[] Shape);
    private sealed record Segment(int A, int B);
    public static CompanionRoutePlan Plan(string world, CompanionPoint start, CompanionPoint finish,
        IEnumerable<CompanionStreet> streets, IEnumerable<CompanionRoute> routes, bool useTransport)
    {
        if (!double.IsFinite(start.X+start.Y+finish.X+finish.Y)) throw new ArgumentException("Invalid coordinates");
        var points = new List<CompanionPoint>();var links = new List<List<Edge>>();
        var grid = new Dictionary<(int,int),List<int>>();var roadSegments = new List<Segment>();
        var cuts = new Dictionary<Segment,List<int>>();
        void Cut(Segment segment,int node){if(!cuts.TryGetValue(segment,out var list))cuts[segment]=list=[];list.Add(node);}
        double Dist(CompanionPoint a,CompanionPoint b)=>CompanionRoutePlanner.Distance(a,b);
        int Plain(CompanionPoint p){points.Add(p);links.Add([]);return points.Count-1;}
        int Road(CompanionPoint p)
        {
            var cell=((int)Math.Floor(p.X/8),(int)Math.Floor(p.Y/8));
            for(var x=cell.Item1-1;x<=cell.Item1+1;x++)for(var y=cell.Item2-1;y<=cell.Item2+1;y++)
                if(grid.TryGetValue((x,y),out var candidates))foreach(var i in candidates)if(Dist(points[i],p)<=3)return i;
            var id=Plain(p);if(!grid.TryGetValue(cell,out var list))grid[cell]=list=[];list.Add(id);return id;
        }
        void Link(int a,int b,string mode,double speed,bool transit=false,bool reverse=true,double wait=0,CompanionPoint[] shape=null)
        {
            shape??=[points[a],points[b]];var length=shape.Zip(shape.Skip(1),Dist).Sum();
            if(a==b&&wait==0)return;
            var edge=new Edge(b,mode,length,length/Math.Max(.1,speed)+wait,transit,shape);links[a].Add(edge);
            if(reverse)links[b].Add(edge with{To=a,Shape=shape.Reverse().ToArray()});
        }
        void Street(int a,int b){if(a!=b){Link(a,b,"Zu Fuß · Straße",5);roadSegments.Add(new(a,b));}}
        foreach(var street in streets.Where(s=>s.World==world))
        {
            var previous=-1;
            foreach(var p in street.Points){var next=Road(p);if(previous>=0)Street(previous,next);previous=next;}
        }
        (CompanionPoint Point,double T) Project(CompanionPoint p,Segment s)
        {
            var a=points[s.A];var b=points[s.B];var dx=b.X-a.X;var dy=b.Y-a.Y;var square=dx*dx+dy*dy;
            var t=square==0?0:Math.Clamp(((p.X-a.X)*dx+(p.Y-a.Y)*dy)/square,0,1);
            return(new(a.X+t*dx,a.Y+t*dy),t);
        }
        // Join actual intersections and small raster-registration gaps, never long
        // free-space bridges. Spatial bins avoid testing every road against every road.
        var bins=new Dictionary<(int,int),List<int>>();var original=roadSegments.ToArray();
        for(var i=0;i<original.Length;i++)
        {
            var a=points[original[i].A];var b=points[original[i].B];
            for(var x=(int)Math.Floor(Math.Min(a.X,b.X)/128);x<=(int)Math.Floor(Math.Max(a.X,b.X)/128);x++)
            for(var y=(int)Math.Floor(Math.Min(a.Y,b.Y)/128);y<=(int)Math.Floor(Math.Max(a.Y,b.Y)/128);y++)
            {if(!bins.TryGetValue((x,y),out var list))bins[(x,y)]=list=[];list.Add(i);}
        }
        var pairs=new HashSet<ulong>();
        foreach(var bin in bins.Values)for(var i=0;i<bin.Count;i++)for(var j=i+1;j<bin.Count;j++)
        {
            var lo=Math.Min(bin[i],bin[j]);var hi=Math.Max(bin[i],bin[j]);if(!pairs.Add(((ulong)lo<<32)|(uint)hi))continue;
            var s=original[lo];var t=original[hi];var a=points[s.A];var b=points[s.B];var c=points[t.A];var d=points[t.B];
            var rx=b.X-a.X;var ry=b.Y-a.Y;var sx=d.X-c.X;var sy=d.Y-c.Y;var determinant=rx*sy-ry*sx;
            if(Math.Abs(determinant)>.0001)
            {
                var u=((c.X-a.X)*sy-(c.Y-a.Y)*sx)/determinant;var v=((c.X-a.X)*ry-(c.Y-a.Y)*rx)/determinant;
                if(u>0&&u<1&&v>0&&v<1){var n=Road(new(a.X+u*rx,a.Y+u*ry));Cut(s,n);Cut(t,n);Link(s.A,n,"Zu Fuß · Straße",5);Link(n,s.B,"Zu Fuß · Straße",5);Link(t.A,n,"Zu Fuß · Straße",5);Link(n,t.B,"Zu Fuß · Straße",5);}
            }
            foreach(var (node,segment) in new[]{(s.A,t),(s.B,t),(t.A,s),(t.B,s)})
            {var (p,f)=Project(points[node],segment);if(f>.001&&f<.999&&Dist(p,points[node])<=8){var n=Road(p);Cut(segment,n);Link(node,n,"Zu Fuß · Straße",5);Link(segment.A,n,"Zu Fuß · Straße",5);Link(n,segment.B,"Zu Fuß · Straße",5);}}
        }
        int Attach(CompanionPoint p,int owner,double maximum)
        {
            var best=double.PositiveInfinity;Segment segment=null;CompanionPoint at=null;
            foreach(var s in original){var projected=Project(p,s).Point;var distance=Dist(p,projected);if(distance<best){best=distance;segment=s;at=projected;}}
            if(segment is null||best>maximum)return -1;
            var node=Road(at);Cut(segment,node);Link(segment.A,node,"Zu Fuß · Straße",5);Link(node,segment.B,"Zu Fuß · Straße",5);
            Link(owner,node,"Zugang · kurze Luftlinie",5);return node;
        }
        var startId=Plain(start);var endId=Plain(finish);Attach(start,startId,250);Attach(finish,endId,250);
        if(Dist(start,finish)<1)Link(startId,endId,"Ziel erreicht",5);
        if(useTransport)
        foreach(var route in routes.Where(r=>r.World==world&&r.Speed>0))
        {
            var vehicle=new Dictionary<(long,long),int>();
            int RideNode(CompanionPoint p){var key=((long)Math.Round(p.X*10),(long)Math.Round(p.Y*10));if(!vehicle.TryGetValue(key,out var n))vehicle[key]=n=Plain(p);return n;}
            foreach(var segment in route.Segments.Concat(route.Connections??[]).Where(s=>s.Length>=2))
                Link(RideNode(segment[0]),RideNode(segment[^1]),route.Kind+" · "+route.Name,route.Speed,true,!route.Cyclic,shape:segment);
            foreach(var stop in route.Stops??[])
            {
                var foot=Plain(stop);Attach(stop,foot,200);var ride=RideNode(stop);
                Link(foot,ride,"Einstieg · "+route.Kind,1,true,false,Math.Max(60,route.BoardingSeconds));
                Link(ride,foot,"Ausstieg",1,true,false);
                if(Dist(start,stop)<=250)Link(startId,foot,"Zugang · kurze Luftlinie",5);
                if(Dist(finish,stop)<=250)Link(endId,foot,"Zugang · kurze Luftlinie",5);
            }
        }
        foreach(var (segment,nodes) in cuts)
        {
            var chain=nodes.Append(segment.A).Append(segment.B).Distinct().OrderBy(n=>Project(points[n],segment).T).ToArray();
            for(var i=1;i<chain.Length;i++)Link(chain[i-1],chain[i],"Zu Fuß · Straße",5);
        }
        CompanionRoutePlan Search(bool transit)
        {
            var cost=Enumerable.Repeat(double.PositiveInfinity,points.Count).ToArray();cost[startId]=0;
            var previous=new (int Node,Edge Edge)?[points.Count];var queue=new PriorityQueue<int,double>();queue.Enqueue(startId,0);
            while(queue.TryDequeue(out var node,out var value))
            {
                if(value>cost[node])continue;if(node==endId)break;
                foreach(var e in links[node]){if(e.Transit&&!transit)continue;var next=value+e.Seconds;if(next>=cost[e.To])continue;cost[e.To]=next;previous[e.To]=(node,e);queue.Enqueue(e.To,next);}
            }
            if(!double.IsFinite(cost[endId]))return new([],"Keine durchgängige Straßenverbindung. Start/Ziel näher an eine Straße oder Haltestelle setzen.");
            var raw=new List<CompanionRouteLeg>();for(var n=endId;previous[n] is {} p;n=p.Node)raw.Add(new(p.Edge.Mode,p.Edge.Meters,p.Edge.Seconds,p.Edge.Shape));raw.Reverse();
            var merged=new List<CompanionRouteLeg>();
            foreach(var leg in raw.Where(l=>l.Meters>.01||l.Seconds>.01))
            {if(merged.Count>0&&merged[^1].Mode==leg.Mode){var old=merged[^1];merged[^1]=old with{Meters=old.Meters+leg.Meters,Seconds=old.Seconds+leg.Seconds,Points=old.Points.Concat(leg.Points.Skip(1)).ToArray()};}else merged.Add(leg);}
            return new(merged.ToArray(),"Kartografische Straßenroute; kurze Zugänge ohne Geländeprüfung. Einstieg enthält geschätzte Wartezeit, keinen Live-Fahrplan.");
        }
        var walking=Search(false);if(!useTransport)return walking;var mixed=Search(true);
        if(walking.Legs.Length>0&&(mixed.Legs.Length==0||walking.Seconds-mixed.Seconds<Math.Max(120,walking.Seconds*.1)))return walking;
        return mixed;
    }
}
