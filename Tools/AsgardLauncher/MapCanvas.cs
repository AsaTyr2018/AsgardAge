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
    internal CompanionMarker[] Markers { get; set; } = [];
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal CompanionPoint? Start { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal CompanionPoint? Finish { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal CompanionRoutePlan? Plan { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool ShowRoutes { get; set; } = true;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool ShowPlayers { get; set; } = true;
    public event Action<CompanionPoint>? PointPicked;
    public event Action<CompanionPoint>? DetailRequested;
    public event Action<CompanionPoint>? HoverPoint;
    private float _zoom = 1;
    private PointF _pan;
    private Point? _drag;
    private readonly ToolTip _tip = new();
    private readonly System.Windows.Forms.Timer _singleClick = new() { Interval = SystemInformation.DoubleClickTime };
    private CompanionPoint? _pendingClick;
    private string _lastTip = "";
    public MapCanvas() { DoubleBuffered = true;Dock = DockStyle.Fill;BackColor = Color.FromArgb(8, 24, 31);Cursor = Cursors.Cross;SetStyle(ControlStyles.Selectable, true);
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
    public void ResetView() { _zoom = 1;_pan = PointF.Empty;Invalidate(); }
    public void Zoom(float multiplier) => ZoomAt(multiplier, new Point(Width / 2, Height / 2));
    private void ZoomAt(float multiplier, Point at)
    {
        var before = World(at);_zoom = Math.Clamp(_zoom * multiplier, 1, 8);
        if (before is not null) { var after = Pixel(before);_pan = new(_pan.X + at.X - after.X, _pan.Y + at.Y - after.Y); }
        if (_zoom == 1) _pan = PointF.Empty;Invalidate();
    }
    protected override void OnMouseWheel(MouseEventArgs e) { ZoomAt(e.Delta > 0 ? 1.25f : 0.8f, e.Location);base.OnMouseWheel(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Focus();if (e.Button == MouseButtons.Right) { _drag = e.Location;Capture = true; }base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { if (e.Button == MouseButtons.Right) { _drag = null;Capture = false; }base.OnMouseUp(e); }
    protected override void OnMouseClick(MouseEventArgs e) { if (e.Button == MouseButtons.Left && World(e.Location) is { } p) { _pendingClick=p;_singleClick.Start(); }base.OnMouseClick(e); }
    protected override void OnMouseDoubleClick(MouseEventArgs e) { _singleClick.Stop();_pendingClick=null;if (World(e.Location) is { } p) DetailRequested?.Invoke(p);base.OnMouseDoubleClick(e); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag is { } old) { _pan = new(_pan.X + e.X - old.X, _pan.Y + e.Y - old.Y);_drag = e.Location;Invalidate(); }
        if (Map is null) return;
        if (World(e.Location) is { } p) HoverPoint?.Invoke(p);
        var marker = Markers.Where(m => m.World == Map.World && (ShowPlayers || m.Kind != "Spieler"))
            .FirstOrDefault(m => { var q = Pixel(new(m.X, m.Y));return Math.Abs(q.X-e.X) < 10 && Math.Abs(q.Y-e.Y) < 10; });
        var text = marker is null ? "" : $"{marker.Name} · {marker.Kind}\nX {marker.X:N1} · Y {marker.Y:N1} · Z {marker.Z:N1}\nInstanz {marker.Instance}";
        if (text != _lastTip) { _tip.SetToolTip(this, text);_lastTip = text; }
        base.OnMouseMove(e);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);var g = e.Graphics;g.SmoothingMode = SmoothingMode.AntiAlias;
        if (Map is null || Texture is null) { g.DrawString("Karte wird geladen …", Font, Brushes.Wheat, 24, 24);return; }
        var rect = ImageRect();g.DrawImage(Texture, rect);g.SetClip(rect);
        void Line(CompanionPoint[] points, Color color, float width, bool dash = false)
        { if (points.Length < 2) return;using var pen = new Pen(color, width);if (dash) pen.DashStyle = DashStyle.Dash;g.DrawLines(pen, points.Select(Pixel).ToArray()); }
        if (ShowRoutes)
        foreach (var route in Routes.Where(r => r.World == Map.World))
        {
            foreach (var segment in route.Segments) Line(segment, route.Kind == "Luftschiff" ? Color.FromArgb(170, 35, 155, 210) : Color.FromArgb(160, 176, 93, 30), 2);
            foreach (var stop in route.Stops ?? []) { var p = Pixel(stop);g.FillRectangle(Brushes.SaddleBrown, p.X-3, p.Y-3, 6, 6); }
        }
        if (Plan is not null) foreach (var leg in Plan.Legs) Line(leg.Points, Color.FromArgb(255, 255, 222, 90), 4, leg.Mode.StartsWith("Zu Fuß"));
        foreach (var marker in Markers.Where(m => m.World == Map.World && (ShowPlayers || m.Kind != "Spieler")))
        {
            var p = Pixel(new(marker.X, marker.Y));using var brush = new SolidBrush(marker.Mine ? Color.LimeGreen : marker.Kind == "Spieler" ? Color.DodgerBlue : Color.DarkOrange);
            g.FillEllipse(Brushes.Black, p.X-6, p.Y-6, 12, 12);g.FillEllipse(brush, p.X-4, p.Y-4, 8, 8);
            g.DrawString(marker.Name, Font, Brushes.Black, p.X+8, p.Y-8);
        }
        void Pin(CompanionPoint? p, string label, Brush color)
        { if (p is null) return;var q = Pixel(p);g.FillEllipse(color, q.X-7, q.Y-7, 14, 14);g.DrawString(label, Font, Brushes.Black, q.X+9, q.Y-9); }
        Pin(Start, "Start", Brushes.LimeGreen);Pin(Finish, "Ziel", Brushes.Red);g.ResetClip();
    }
}
