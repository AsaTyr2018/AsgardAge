using Asgard.Companion;

namespace AsgardLauncher;

internal sealed class MapPane : UserControl
{
    private readonly CompanionClient _api;
    private CompanionAtlas? _atlas;
    private readonly MapCanvas _map = new();
    private readonly ComboBox _selector = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly CheckBox _transport = new() { Text = "Mit Verkehrsmitteln", Checked = true, AutoSize = true };
    private readonly Label _hint = new() { AutoSize = true, ForeColor = Color.Wheat };
    private readonly ListBox _directions = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(21,45,52), ForeColor = Color.White, BorderStyle = BorderStyle.None, HorizontalScrollbar = true };
    private readonly Dictionary<string, Image> _images = new();
    private bool _pickStart = true;
    private bool _loading;
    private int _imageGeneration;
    private string _currentWorld = "";
    private sealed record Choice(CompanionMap Map) { public override string ToString() => (Map.Key.StartsWith('w') ? "Welt · " : Map.Key.StartsWith('z') ? "Gebiet · " : "Detail · ") + Map.Name; }
    public MapPane(CompanionClient api)
    {
        _api=api;Dock=DockStyle.Fill;
        var layout=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1, RowCount=5 };
        foreach(var h in new[]{46f,42f}) layout.RowStyles.Add(new(SizeType.Absolute,h));
        layout.RowStyles.Add(new(SizeType.Percent,100));layout.RowStyles.Add(new(SizeType.Absolute,110));layout.RowStyles.Add(new(SizeType.Absolute,30));
        var toolbar=new FlowLayoutPanel { Dock=DockStyle.Fill, WrapContents=false };toolbar.Controls.Add(_selector);
        Button Add(string text,Action action) { var b=new Button { Text=text,AutoSize=true,FlatStyle=FlatStyle.Flat,ForeColor=Color.Wheat };b.Click+=(_,_)=>action();toolbar.Controls.Add(b);return b; }
        Add("+",()=>_map.Zoom(1.25f));Add("−",()=>_map.Zoom(.8f));Add("Gesamt",()=>_map.ResetView());
        var back=Add("Übergeordnet",()=> { var parent=_atlas?.Maps.FirstOrDefault(m=>m.Key==_map.Map?.Parent);if(parent is not null)Select(parent); });
        Add("Meine Position",()=> { var me=_map.Markers.FirstOrDefault(m=>m.Mine);if(me is null){_hint.Text="Kein eigener Charakter in einer öffentlichen Welt online.";return;}var map=_atlas?.Maps.Where(m=>m.World==me.World && Inside(m,new(me.X,me.Y))).OrderBy(m=>m.Width*m.Height).FirstOrDefault();if(map is not null)Select(map);_map.Start=new(me.X,me.Y);_pickStart=false;Plan(); });
        layout.Controls.Add(toolbar,0,0);
        var options=new FlowLayoutPanel { Dock=DockStyle.Fill,WrapContents=false };
        var routes=new CheckBox { Text="Verkehrsrouten",Checked=true,AutoSize=true };routes.CheckedChanged+=(_,_)=>{_map.ShowRoutes=routes.Checked;_map.Invalidate();};options.Controls.Add(routes);
        var players=new CheckBox { Text="Spieler",Checked=true,AutoSize=true };players.CheckedChanged+=(_,_)=>{_map.ShowPlayers=players.Checked;_map.Invalidate();};options.Controls.Add(players);options.Controls.Add(_transport);_transport.CheckedChanged+=(_,_)=>Plan();
        var start=new Button { Text="Start setzen",AutoSize=true };start.Click+=(_,_)=>{_pickStart=true;_hint.Text="Startpunkt auf der Karte anklicken.";};options.Controls.Add(start);
        var end=new Button { Text="Ziel setzen",AutoSize=true };end.Click+=(_,_)=>{_pickStart=false;_hint.Text="Zielpunkt auf der Karte anklicken.";};options.Controls.Add(end);
        var clear=new Button { Text="Route löschen",AutoSize=true };clear.Click+=(_,_)=>{_map.Start=_map.Finish=null;_map.Plan=null;_directions.Items.Clear();_pickStart=true;_map.Invalidate();};options.Controls.Add(clear);
        layout.Controls.Add(options,0,1);layout.Controls.Add(_map,0,2);layout.Controls.Add(_directions,0,3);layout.Controls.Add(_hint,0,4);Controls.Add(layout);
        _selector.SelectedIndexChanged+=async(_,_)=>{if(_selector.SelectedItem is Choice c)await Load(c.Map);};
        _map.PointPicked+=p=>{if(_pickStart){_map.Start=p;_pickStart=false;}else _map.Finish=p;Plan();};
        _map.DetailRequested+=p=>{var child=_atlas?.Maps.Where(m=>m.World==_map.Map?.World && m.Parent==_map.Map?.Key && Inside(m,p)).OrderBy(m=>m.Width*m.Height).FirstOrDefault();if(child is not null)Select(child);};
        _map.HoverPoint+=p=>_hint.Text=$"X {p.X:N1} · Y {p.Y:N1} | Mausrad: Zoom · Rechtsziehen: Verschieben · Doppelklick: Detailkarte";
    }
    private static bool Inside(CompanionMap m,CompanionPoint p)=>p.X>=m.X&&p.X<=m.X+m.Width&&p.Y>=m.Y&&p.Y<=m.Y+m.Height;
    private void Select(CompanionMap map) { var choice=_selector.Items.Cast<Choice>().FirstOrDefault(c=>c.Map.Key==map.Key);if(choice is not null)_selector.SelectedItem=choice; }
    private async Task Load(CompanionMap map)
    {
        var generation=++_imageGeneration;
        try
        {
            if(!_images.TryGetValue(map.Key,out var image)){image=await _api.MapImage(map.Key);if(IsDisposed){image.Dispose();return;}_images[map.Key]=image;}
            if(generation!=_imageGeneration)return;
            if(_currentWorld!=map.World){_map.Start=_map.Finish=null;_map.Plan=null;_directions.Items.Clear();_currentWorld=map.World;}
            _map.Map=map;_map.Texture=image;_map.ResetView();
        }
        catch(Exception ex) when(ex is HttpRequestException or UnauthorizedAccessException or TaskCanceledException){if(!IsDisposed)_hint.Text=ex.Message;}
    }
    private void Plan()
    {
        if(_map.Map is null || _map.Start is null || _map.Finish is null){_hint.Text=_map.Start is null?"Startpunkt anklicken.":"Zielpunkt anklicken.";_map.Invalidate();return;}
        _map.Plan=CompanionRoutePlanner.Plan(_map.Map.World,_map.Start,_map.Finish,_map.Routes,_transport.Checked);
        _directions.Items.Clear();_directions.Items.Add($"{_map.Plan.Meters/1000:N2} km · ca. {Math.Ceiling(_map.Plan.Seconds/60):N0} min Fahr-/Laufzeit, ohne Wartezeit");
        foreach(var leg in _map.Plan.Legs)_directions.Items.Add($"{leg.Mode} · {leg.Meters:N0} m · {Math.Ceiling(leg.Seconds/60):N0} min");
        _directions.Items.Add("Fußwege sind Luftlinien ohne Gelände-/Kollisionsprüfung. Verkehr nur aus geladenen Server-Routendaten.");_map.Invalidate();
    }
    public async Task RefreshLive()
    {
        if(_loading || IsDisposed)return;_loading=true;
        try
        {
            if(_atlas is null){var atlas=await _api.Atlas();if(IsDisposed)return;_atlas=atlas;_map.Routes=atlas.Routes;foreach(var m in atlas.Maps.OrderBy(m=>m.Key.StartsWith('w')?0:m.Key.StartsWith('z')?1:2).ThenBy(m=>m.Name))_selector.Items.Add(new Choice(m));Select(atlas.Maps.FirstOrDefault(m=>m.Key=="w2")??atlas.Maps.First());}
            var live=await _api.MapLive();if(IsDisposed)return;_map.Markers=live.Markers;_map.Invalidate();
            _hint.Text=$"Live {live.CheckedAt.ToLocalTime():HH:mm:ss} · {live.Markers.Count(m=>m.Kind=="Spieler")} Spieler · {_atlas.Routes.Length} Verkehrsrouten";
        }
        finally{_loading=false;}
    }
    internal void Preview(CompanionAtlas atlas,Image image)
    { _atlas=atlas;_map.Map=atlas.Maps[0];_map.Texture=image;_map.Routes=atlas.Routes;_map.Start=new(_map.Map.X+_map.Map.Width*.3,_map.Map.Y+_map.Map.Height*.4);_map.Finish=new(_map.Map.X+_map.Map.Width*.7,_map.Map.Y+_map.Map.Height*.6);Plan(); }
    protected override void Dispose(bool disposing){if(disposing)foreach(var image in _images.Values)image.Dispose();base.Dispose(disposing);}
}
