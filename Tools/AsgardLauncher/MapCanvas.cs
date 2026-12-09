using System.ComponentModel;
using System.Drawing.Drawing2D;
using Asgard.Companion;

namespace AsgardLauncher;

internal sealed class MapCanvas : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal CompanionMap? Map { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Image? Texture { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal CompanionRoute[] Routes { get; set; } = [];
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal CompanionMap[] AtlasMaps { get; set; } = [];
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal CompanionMarker[] Markers { get; set; } = [];
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal CompanionPoint? Start { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal CompanionPoint? Finish { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal CompanionRoutePlan? Plan { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool ShowRoutes { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool ShowPlayers { get; set; } = true;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal CompanionResourceNode[] Resources { get; set; } = [];
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Dictionary<uint,CompanionResourceType> ResourceTypes { get; set; } = [];
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal uint SelectedResource { get; set; }
    public event Action<CompanionResourceNode>? ResourcePicked;
    private readonly List<(RectangleF Bounds,CompanionResourceNode Node,int Count)> _resourceHits=[];
    public event Action<CompanionPoint>? PointPicked;
    public event Action<CompanionPoint>? DetailRequested;
    public event Action<CompanionPoint>? HoverPoint;
    public event Action<CompanionPoint>? ZoomDetailRequested;
    public event Action<CompanionPoint>? ZoomParentRequested;
    private float _zoom = 1;
    private PointF _pan;
    private Point? _drag;
    private Point? _press;
    private bool _panning,_suppressClick;
    private readonly ToolTip _tip = new();
    private readonly System.Windows.Forms.Timer _singleClick = new() { Interval = SystemInformation.DoubleClickTime };
    private CompanionPoint? _pendingClick;
    private string _lastTip = "";
    private CompanionMap? _hoverArea;
    public MapCanvas() { DoubleBuffered = true;ResizeRedraw = true;Dock = DockStyle.Fill;BackColor = Color.FromArgb(8, 24, 31);Cursor = Cursors.Cross;SetStyle(ControlStyles.Selectable, true);
        _singleClick.Tick += (_,_) => { _singleClick.Stop();if(_pendingClick is { } p)PointPicked?.Invoke(p);_pendingClick=null; }; }
    protected override void Dispose(bool disposing) { if (disposing) { _tip.Dispose();_singleClick.Dispose(); }base.Dispose(disposing); }
    private RectangleF ImageRect()
    {
        var aspect = (float)(Map?.ImageWidth ?? 928) / Math.Max(1, Map?.ImageHeight ?? 556);
        var width = Math.Min(Width, Height * aspect);var height = width / aspect;
        return new((Width - width * _zoom) / 2 + _pan.X, (Height - height * _zoom) / 2 + _pan.Y, width * _zoom, height * _zoom);
    }
    private PointF Pixel(CompanionPoint point)
    { var r = ImageRect();var p = CompanionRoutePlanner.Project(Map!, point);return new(r.X + (float)p.X * r.Width, r.Y + (float)p.Y * r.Height); }
    private CompanionPoint? World(Point point)
    { var r = ImageRect();return Map is not null && r.Contains(point) ? CompanionRoutePlanner.Unproject(Map, (point.X-r.X)/r.Width, (point.Y-r.Y)/r.Height) : null; }
    public void ResetView() { _singleClick.Stop();_pendingClick=null;_zoom = 1;_pan = PointF.Empty;_hoverArea=null;Invalidate(); }
    public void Zoom(float multiplier) => ZoomAt(multiplier, new Point(Width / 2, Height / 2));
    private void ZoomAt(float multiplier, Point at)
    {
        if(multiplier<1 && _zoom<=1.01f && World(at) is {} parentPoint){ZoomParentRequested?.Invoke(parentPoint);return;}
        var before = World(at);_zoom = Math.Clamp(_zoom * multiplier, 1, 8);
        if (before is not null) { var after = Pixel(before);_pan = new(_pan.X + at.X - after.X, _pan.Y + at.Y - after.Y); }
        if (_zoom == 1) _pan = PointF.Empty;Invalidate();
        if(multiplier>1 && _zoom>=1.9f && before is not null)ZoomDetailRequested?.Invoke(before);
    }
    protected override void OnMouseWheel(MouseEventArgs e) { ZoomAt(e.Delta > 0 ? 1.25f : 0.8f, e.Location);base.OnMouseWheel(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        if(e.Button is MouseButtons.Left or MouseButtons.Right)
        {_press=_drag=e.Location;_panning=e.Button==MouseButtons.Right;_suppressClick=false;Capture=true;}
        base.OnMouseDown(e);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if(e.Button is MouseButtons.Left or MouseButtons.Right){_drag=_press=null;_panning=false;Capture=false;Cursor=Cursors.Cross;}
        base.OnMouseUp(e);
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if(!Capture){_drag=_press=null;_panning=false;Cursor=Cursors.Cross;}
        base.OnMouseCaptureChanged(e);
    }
    protected override void OnMouseClick(MouseEventArgs e)
    {
        if(_suppressClick){_suppressClick=false;return;}
        if(e.Button==MouseButtons.Left&&_resourceHits.FirstOrDefault(h=>h.Bounds.Contains(e.Location)) is var hit&&hit.Node is not null)
        {
            _singleClick.Stop();_pendingClick=null;
            if(hit.Count>1&&_zoom<7.9f)ZoomAt(1.6f,e.Location);
            else{SelectedResource=hit.Node.Id;ResourcePicked?.Invoke(hit.Node);Invalidate();}
            return;
        }
        if (e.Button == MouseButtons.Left && World(e.Location) is { } p) { _pendingClick=p;_singleClick.Start(); }base.OnMouseClick(e);
    }
    protected override void OnMouseDoubleClick(MouseEventArgs e) { if(_suppressClick||_panning)return;_singleClick.Stop();_pendingClick=null;if (World(e.Location) is { } p) DetailRequested?.Invoke(p);base.OnMouseDoubleClick(e); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if(_drag is {} old&&_press is {} press)
        {
            if(!_panning&&(Math.Abs(e.X-press.X)>Math.Max(4,SystemInformation.DragSize.Width/2)||Math.Abs(e.Y-press.Y)>Math.Max(4,SystemInformation.DragSize.Height/2)))_panning=true;
            if(_panning)
            {
                _suppressClick=true;_singleClick.Stop();_pendingClick=null;_hoverArea=null;_tip.Hide(this);_lastTip="";
                _pan=new(_pan.X+e.X-old.X,_pan.Y+e.Y-old.Y);_drag=e.Location;Cursor=Cursors.SizeAll;Invalidate();
                base.OnMouseMove(e);return;
            }
        }
        if (Map is null) return;
        if (World(e.Location) is { } p) { HoverPoint?.Invoke(p);var area=CompanionMapNavigation.Detail(AtlasMaps,Map,p);if(area?.Key!=_hoverArea?.Key){_hoverArea=area;Invalidate();} }
        var marker = Markers.Where(m => m.World == Map.World && (ShowPlayers || m.Kind != "Spieler"))
            .FirstOrDefault(m => { var q = Pixel(new(m.X, m.Y));return Math.Abs(q.X-e.X) < 10 && Math.Abs(q.Y-e.Y) < 10; });
        var resource=_resourceHits.FirstOrDefault(h=>h.Bounds.Contains(e.Location));
        var text = resource.Node is not null ? resource.Count>1 ? UiText.F($"{resource.Count} resource locations · Click to zoom") :
            ResourceTip(resource.Node) :
            marker is null ? _hoverArea is null ? "" : $"{_hoverArea.Name}\nClick or zoom in to open the original detail map" : $"{marker.Name} · {UiText.T(marker.Kind)}\nX {marker.X:N1} · Y {marker.Y:N1} · Z {marker.Z:N1}\n{UiText.F($"Instance {marker.Instance}")}";
        if (text != _lastTip) { _tip.SetToolTip(this, UiText.T(text));_lastTip = text; }
        base.OnMouseMove(e);
    }
    private string ResourceTip(CompanionResourceNode node)
    {
        var type=ResourceTypes.GetValueOrDefault(node.TemplateId);
        return $"{type?.Name} · {UiText.T(type?.Kind??"Standard")}\n{UiText.T(type?.Note is {Length:>0} ? type.Note : "Potential location · Harvest readiness unknown")}\nX {node.X:N1} · Y {node.Y:N1}";
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);_resourceHits.Clear();var g = e.Graphics;g.SmoothingMode = SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        if (Map is null || Texture is null) { g.DrawString(UiText.T("Loading map …"), Font, Brushes.Wheat, 24, 24);return; }
        var rect = ImageRect();g.DrawImage(Texture, rect);g.SetClip(rect);
        void Line(CompanionPoint[] points, Color color, float width, bool dash = false)
        { if (points.Length < 2) return;using var pen = new Pen(color, width){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};if (dash) pen.DashStyle = DashStyle.Dash;g.DrawLines(pen, points.Select(Pixel).ToArray()); }
        if (ShowRoutes)
        {
            // Outline the entire network before painting any centers. A later
            // return path's casing must never erase the outbound path's color.
            var routes=Routes.Where(r=>r.World==Map.World).ToArray();
            foreach(var route in routes)
                foreach(var segment in route.Segments.Concat(route.Connections??[]))Line(segment,Color.FromArgb(235,12,30,37),5);
            foreach(var route in routes.OrderBy(r=>r.Kind=="Luftschiff"))
                foreach(var segment in route.Segments.Concat(route.Connections??[]))
                    Line(segment,route.Kind=="Luftschiff"?Color.FromArgb(255,60,207,255):Color.FromArgb(255,255,177,70),2.6f);
        }
        if(_hoverArea is not null)
        {
            var a=Pixel(new(_hoverArea.X,_hoverArea.Y+_hoverArea.Height));var b=Pixel(new(_hoverArea.X+_hoverArea.Width,_hoverArea.Y));
            using var outline=new Pen(Color.FromArgb(180,240,217,140),2){DashStyle=DashStyle.Dot};g.DrawRectangle(outline,a.X,a.Y,b.X-a.X,b.Y-a.Y);
        }
        if (Plan is not null) foreach (var leg in Plan.Legs.Where(l=>l.Meters>0))
        {
            Line(leg.Points,Color.FromArgb(180,30,39,40),8);
            Line(leg.Points,leg.Mode.StartsWith("Zu Fuß")||leg.Mode.StartsWith("Zugang")?Color.FromArgb(255,255,215,75):Color.FromArgb(255,40,190,245),4,leg.Mode.StartsWith("Zugang"));
        }
        // Fixed screen-space bins keep the world overview readable without loading any zones.
        foreach(var cluster in Resources.Where(n=>n.DisplayWorld==Map.World)
            .Select(n=>(Node:n,Pixel:Pixel(new(n.X,n.Y))))
            .Where(n=>ClientRectangle.Contains(Point.Round(n.Pixel))&&rect.Contains(n.Pixel))
            .GroupBy(n=>((int)(n.Pixel.X/26),(int)(n.Pixel.Y/26))))
        {
            var count=cluster.Count();var node=cluster.First().Node;
            var p=new PointF(cluster.Average(n=>n.Pixel.X),cluster.Average(n=>n.Pixel.Y));
            var category=ResourceTypes.GetValueOrDefault(node.TemplateId)?.Category;
            using var brush=new SolidBrush(category=="Mining"?Color.FromArgb(245,179,211,240):category=="Trees"?Color.FromArgb(245,70,181,99):category=="Marine"?Color.FromArgb(245,80,224,205):Color.FromArgb(245,217,177,247));
            var size=count>1?18:12;var bounds=new RectangleF(p.X-size/2f,p.Y-size/2f,size,size);
            g.FillEllipse(Brushes.Black,bounds.X-2,bounds.Y-2,size+4,size+4);
            if(category=="Mining"&&count==1)g.FillPolygon(brush,new PointF[]{new(p.X,p.Y-7),new(p.X+7,p.Y),new(p.X,p.Y+7),new(p.X-7,p.Y)});
            else if(category=="Trees"&&count==1)g.FillPolygon(brush,new PointF[]{new(p.X,p.Y-8),new(p.X+7,p.Y+6),new(p.X-7,p.Y+6)});
            else g.FillEllipse(brush,bounds);
            if(count>1)TextRenderer.DrawText(g,count.ToString(),Font,Rectangle.Round(bounds),Color.Black,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.PreserveGraphicsClipping);
            if(node.Id==SelectedResource){using var selected=new Pen(Color.White,2);g.DrawEllipse(selected,p.X-11,p.Y-11,22,22);}
            _resourceHits.Add((new(bounds.X-4,bounds.Y-4,bounds.Width+8,bounds.Height+8),node,count));
        }
        // Transport names belong in hover details. Cluster nearby motors instead
        // of painting dozens of overlapping IDs over the underlying map labels.
        var transports=Markers.Where(m=>m.World==Map.World&&m.Kind!="Spieler")
            .Select(m=>(Marker:m,Pixel:Pixel(new(m.X,m.Y)))).Where(x=>ClientRectangle.Contains(Point.Round(x.Pixel)))
            .GroupBy(x=>((int)(x.Pixel.X/24),(int)(x.Pixel.Y/24)));
        foreach(var cluster in transports)
        {var first=cluster.First().Pixel;var count=cluster.Count();var size=count>1?12:7;g.FillEllipse(Brushes.SaddleBrown,first.X-size/2f,first.Y-size/2f,size,size);g.DrawEllipse(Pens.Wheat,first.X-size/2f,first.Y-size/2f,size,size);if(count>1)g.DrawString(count.ToString(),Font,Brushes.White,first.X+8,first.Y-8);}
        var occupied=new List<RectangleF>();
        foreach (var marker in Markers.Where(m => m.World == Map.World && ShowPlayers && m.Kind=="Spieler").OrderByDescending(m=>m.Mine))
        {
            var p = Pixel(new(marker.X, marker.Y));using var brush = new SolidBrush(marker.Mine ? Color.LimeGreen : marker.Kind == "Spieler" ? Color.DodgerBlue : Color.DarkOrange);
            g.FillEllipse(Brushes.Black, p.X-6, p.Y-6, 12, 12);g.FillEllipse(brush, p.X-4, p.Y-4, 8, 8);
            var size=g.MeasureString(marker.Name,Font);var label=new RectangleF(p.X+8,p.Y-10,size.Width+6,size.Height+2);
            if(!occupied.Any(r=>r.IntersectsWith(label))){using var background=new SolidBrush(Color.FromArgb(210,15,34,40));g.FillRectangle(background,label);g.DrawString(marker.Name,Font,Brushes.White,label.X+3,label.Y+1);occupied.Add(label);}
        }
        void Pin(CompanionPoint? p, string label, Brush color)
        { if (p is null) return;var q = Pixel(p);g.FillEllipse(color, q.X-7, q.Y-7, 14, 14);g.DrawString(UiText.T(label), Font, Brushes.Black, q.X+9, q.Y-9); }
        Pin(Start, "Start", Brushes.LimeGreen);Pin(Finish, "Ziel", Brushes.Red);g.ResetClip();
    }
}
