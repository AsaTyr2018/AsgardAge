using Asgard.Companion;

namespace AsgardLauncher;

internal sealed class MapPane : UserControl
{
    private readonly CompanionClient _api;
    private CompanionAtlas? _atlas;
    private readonly MapCanvas _map = new();
    private readonly ComboBox _selector = new() { DropDownStyle=ComboBoxStyle.DropDownList,Width=250 };
    private readonly CheckBox _transport = new() { Text="Mit Verkehrsmitteln",Checked=true,AutoSize=true };
    private readonly Label _hint = new() { Dock=DockStyle.Fill,AutoEllipsis=true,ForeColor=Color.Wheat };
    private readonly FlowLayoutPanel _breadcrumb = new() { Dock=DockStyle.Fill,WrapContents=false };
    private readonly ListBox _directions = new() { Dock=DockStyle.Fill,BackColor=Color.FromArgb(21,45,52),ForeColor=Color.White,BorderStyle=BorderStyle.None,HorizontalScrollbar=true };
    private readonly Dictionary<string,Image> _images = new();
    private int _pickMode, _imageGeneration, _planGeneration;
    private bool _loading, _preview;
    private sealed record Choice(CompanionMap Map)
    {
        public override string ToString() => (Map.Key.StartsWith('w')?"Welt · ":Map.Key.StartsWith('z')?"Gebiet · ":"Detail · ")+Map.Name;
    }
    public MapPane(CompanionClient api)
    {
        _api=api;Dock=DockStyle.Fill;
        var layout=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=6 };
        layout.RowStyles.Add(new(SizeType.Absolute,42));layout.RowStyles.Add(new(SizeType.Absolute,36));layout.RowStyles.Add(new(SizeType.Absolute,38));
        layout.RowStyles.Add(new(SizeType.Percent,100));layout.RowStyles.Add(new(SizeType.Absolute,130));layout.RowStyles.Add(new(SizeType.Absolute,26));
        var toolbar=new FlowLayoutPanel { Dock=DockStyle.Fill,WrapContents=false };toolbar.Controls.Add(_selector);
        Add(toolbar,"+",()=>_map.Zoom(1.25f));Add(toolbar,"−",()=>_map.Zoom(.8f));Add(toolbar,"Gesamt",()=>_map.ResetView());
        Add(toolbar,"Übergeordnet",ParentMap);Add(toolbar,"Meine Position",MyPosition);
        layout.Controls.Add(toolbar,0,0);layout.Controls.Add(_breadcrumb,0,1);
        var options=new FlowLayoutPanel { Dock=DockStyle.Fill,WrapContents=false };
        var routes=new CheckBox { Text="Alle Linien",Checked=false,AutoSize=true };
        routes.CheckedChanged+=(_,_)=>{_map.ShowRoutes=routes.Checked;_map.Invalidate();};options.Controls.Add(routes);
        var players=new CheckBox { Text="Spieler",Checked=true,AutoSize=true };
        players.CheckedChanged+=(_,_)=>{_map.ShowPlayers=players.Checked;_map.Invalidate();};options.Controls.Add(players);
        options.Controls.Add(_transport);_transport.CheckedChanged+=(_,_)=>_ = Recalculate();
        Add(options,"Start setzen",()=>{_pickMode=1;_hint.Text="Startpunkt auf der Karte anklicken.";});
        Add(options,"Ziel setzen",()=>{_pickMode=2;_hint.Text="Zielpunkt auf der Karte anklicken.";});
        Add(options,"Route löschen",()=>{_planGeneration++;_map.Start=_map.Finish=null;_map.Plan=null;_directions.Items.Clear();_pickMode=0;_map.Invalidate();});
        layout.Controls.Add(options,0,2);layout.Controls.Add(_map,0,3);layout.Controls.Add(_directions,0,4);layout.Controls.Add(_hint,0,5);Controls.Add(layout);
        _selector.SelectedIndexChanged+=async(_,_)=>{if(!_preview && _selector.SelectedItem is Choice c)await LoadMap(c.Map);};
        _map.PointPicked+=p=>
        {
            if(_pickMode==0){Detail(p);return;}
            if(_pickMode==1)_map.Start=p;else _map.Finish=p;
            _pickMode=0;_ = Recalculate();
        };
        _map.DetailRequested+=Detail;_map.ZoomDetailRequested+=Detail;_map.ZoomParentRequested+=_=>ParentMap();
        _map.HoverPoint+=p=>_hint.Text=$"X {p.X:N1} · Y {p.Y:N1} | Klicken/Mausrad: Detailstufen · Rechtsziehen: Verschieben";
    }
    private static void Add(Control parent,string text,Action action)
    {
        var b=new Button {Text=text,AutoSize=true,FlatStyle=FlatStyle.Flat,ForeColor=Color.Wheat,UseMnemonic=false};
        b.Click+=(_,_)=>action();parent.Controls.Add(b);
    }
    private void ParentMap()
    {
        if(_map.Map is null)return;
        var parent=_atlas?.Maps.FirstOrDefault(m=>m.Key==_map.Map.Parent&&m.World==_map.Map.World);
        if(parent is not null)Select(parent);
    }
    private void Detail(CompanionPoint point)
    {
        if(_atlas is null||_map.Map is null)return;
        var child=CompanionMapNavigation.Detail(_atlas.Maps,_map.Map,point);
        if(child is not null)Select(child);
        else _hint.Text=$"{_map.Map.Name}: höchste verfügbare Original-Detailstufe.";
    }
    private void Select(CompanionMap map)
    {
        var choice=_selector.Items.Cast<Choice>().FirstOrDefault(c=>c.Map.Key==map.Key);
        if(choice is not null)_selector.SelectedItem=choice;
    }
    private void Breadcrumb()
    {
        foreach(var c in _breadcrumb.Controls.Cast<Control>().ToArray())c.Dispose();_breadcrumb.Controls.Clear();
        if(_atlas is null||_map.Map is null)return;
        foreach(var map in CompanionMapNavigation.Breadcrumb(_atlas.Maps,_map.Map))Add(_breadcrumb,map.Name,()=>Select(map));
        _hint.Text=$"{_map.Map.Name} · {_map.Map.ImageWidth}×{_map.Map.ImageHeight} · {CompanionMapNavigation.Children(_atlas.Maps,_map.Map).Length} Detailkarten";
    }
    private void MyPosition()
    {
        var me=_map.Markers.FirstOrDefault(m=>m.Mine);
        if(me is null){_hint.Text="Kein eigener Charakter in einer öffentlichen Welt online.";return;}
        var point=new CompanionPoint(me.X,me.Y);
        var map=_atlas?.Maps.Where(m=>m.World==me.World&&CompanionMapNavigation.Contains(m,point)).OrderBy(m=>m.Width*m.Height).FirstOrDefault();
        if(map is not null)Select(map);_map.Start=point;_pickMode=2;_ = Recalculate();
    }
    private async Task LoadMap(CompanionMap map)
    {
        var generation=++_imageGeneration;
        try
        {
            if(!_images.TryGetValue(map.Key,out var image))
            {
                image=await _api.MapImage(map.Key);
                if(IsDisposed){image.Dispose();return;}
                _images[map.Key]=image;
            }
            if(generation!=_imageGeneration||IsDisposed)return;
            if(_map.Map?.World!=map.World){_planGeneration++;_map.Start=_map.Finish=null;_map.Plan=null;_directions.Items.Clear();}
            _map.Map=map;_map.Texture=image;_map.ResetView();Breadcrumb();
        }
        catch(Exception ex) when(ex is HttpRequestException or UnauthorizedAccessException or TaskCanceledException)
        {if(!IsDisposed)_hint.Text=ex.Message;}
    }
    private async Task Recalculate()
    {
        var generation=++_planGeneration;
        if(_atlas is null||_map.Map is null||_map.Start is null||_map.Finish is null)
        {_map.Plan=null;_map.Invalidate();_hint.Text=_map.Start is null?"Mit »Start setzen« beginnen.":"Mit »Ziel setzen« den Zielpunkt wählen.";return;}
        var world=_map.Map.World;var start=_map.Start;var finish=_map.Finish;var useTransport=_transport.Checked;var atlas=_atlas;
        _directions.Items.Clear();_directions.Items.Add("Straßenroute wird berechnet …");
        try
        {
            var result=await Task.Run(()=>CompanionRoutePlanner.Plan(world,start,finish,atlas.Routes,useTransport,atlas.Streets??[]));
            if(IsDisposed||generation!=_planGeneration)return;
            _map.Plan=result;_directions.Items.Clear();
            if(result.Legs.Length>0)
            {
                _directions.Items.Add($"{result.Meters/1000:N2} km · ca. {Math.Ceiling(result.Seconds/60):N0} min einschließlich geschätzter Einstiegszeit");
                foreach(var leg in result.Legs)_directions.Items.Add($"{leg.Mode} · {leg.Meters:N0} m · {Math.Ceiling(leg.Seconds/60):N0} min");
            }
            _directions.Items.Add(result.Message);_map.Invalidate();
        }
        catch(Exception ex){if(!IsDisposed&&generation==_planGeneration)_directions.Items.Add("Route nicht verfügbar: "+ex.Message);}
    }
    public async Task RefreshLive()
    {
        if(_loading||IsDisposed)return;_loading=true;
        try
        {
            if(_atlas is null)
            {
                var atlas=await _api.Atlas();if(IsDisposed)return;_atlas=atlas;_map.Routes=atlas.Routes;_map.AtlasMaps=atlas.Maps;
                foreach(var m in atlas.Maps.OrderBy(m=>m.Key.StartsWith('w')?0:m.Key.StartsWith('z')?1:2).ThenBy(m=>m.Name))_selector.Items.Add(new Choice(m));
                Select(atlas.Maps.FirstOrDefault(m=>m.Key=="w2")??atlas.Maps.First());
            }
            var live=await _api.MapLive();if(IsDisposed)return;_map.Markers=live.Markers;_map.Invalidate();
        }
        finally{_loading=false;}
    }
    internal void Preview(CompanionAtlas atlas,Image image)
    {
        _preview=true;_atlas=atlas;_map.Map=atlas.Maps.Single(m=>m.Key=="z9");_map.Texture=image;_map.Routes=atlas.Routes;_map.AtlasMaps=atlas.Maps;
        foreach(var m in atlas.Maps)_selector.Items.Add(new Choice(m));_selector.SelectedItem=_selector.Items.Cast<Choice>().Single(c=>c.Map.Key=="z9");
        Breadcrumb();var candidates=(atlas.Streets??[]).Where(s=>s.World==_map.Map.World).SelectMany(s=>s.Points).Where(p=>CompanionMapNavigation.Contains(_map.Map,p)).ToArray();
        CompanionPoint Nearby(double x,double y){var p=new CompanionPoint(_map.Map.X+_map.Map.Width*x,_map.Map.Y+_map.Map.Height*y);return candidates.OrderBy(q=>CompanionRoutePlanner.Distance(p,q)).FirstOrDefault()??p;}
        _map.Start=Nearby(.3,.4);_map.Finish=Nearby(.7,.6);
        _map.Plan=CompanionRoutePlanner.Plan(_map.Map.World,_map.Start,_map.Finish,atlas.Routes,true,atlas.Streets??[]);
        foreach(var leg in _map.Plan.Legs)_directions.Items.Add($"{leg.Mode} · {leg.Meters:N0} m");
        _directions.Items.Add(_map.Plan.Message);
    }
    protected override void Dispose(bool disposing){if(disposing)foreach(var image in _images.Values)image.Dispose();base.Dispose(disposing);}
}
