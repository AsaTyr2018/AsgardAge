using Asgard.Companion;

namespace AsgardLauncher;

internal sealed class MapPane : UserControl
{
    private readonly CompanionClient _api;
    private readonly Action<Exception>? _error;
    private CompanionAtlas? _atlas;
    private readonly MapCanvas _map = new();
    private readonly ComboBox _selector = new() { DropDownStyle=ComboBoxStyle.DropDownList,Width=250 };
    private readonly CheckBox _transport = new() { Text="Use transport",Checked=true,AutoSize=true };
    private readonly Label _hint = new() { Dock=DockStyle.Fill,AutoEllipsis=true,ForeColor=Color.Wheat };
    private readonly FlowLayoutPanel _breadcrumb = new() { Dock=DockStyle.Fill,WrapContents=false };
    private readonly ListBox _directions = new() { Dock=DockStyle.Fill,BackColor=Color.FromArgb(21,45,52),ForeColor=Color.White,BorderStyle=BorderStyle.None,HorizontalScrollbar=true };
    private readonly Dictionary<string,Image> _images = new();
    private int _pickMode, _imageGeneration, _planGeneration;
    private bool _loading, _preview;
    private readonly SplitContainer _workspace=new(){Dock=DockStyle.Fill,FixedPanel=FixedPanel.Panel2,Panel2Collapsed=true,SplitterWidth=5};
    private readonly ToolStrip _toolbar=new(){Dock=DockStyle.Fill,GripStyle=ToolStripGripStyle.Hidden,BackColor=Color.FromArgb(21,45,52),ForeColor=Color.Wheat,Padding=new Padding(5,2,5,2)};
    private readonly List<(ToolStripItem Item,string Source)> _captions=[];
    private readonly List<(Control Control,string Source)> _zoomTips=[];
    private ToolStripButton _planner=null!;
    private readonly ToolTip _tips=new();
    private CompanionResourceCatalog? _resources;
    private bool _resourcesLoading;
    private bool _showResources;
    private readonly CancellationTokenSource _lifetime=new();
    private readonly SmoothPanel _resourcePanel=new(){Size=new Size(290,344),BackColor=Color.FromArgb(21,45,52),Padding=new Padding(12),Visible=false};
    private readonly ComboBox _resourceCategory=new(){DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
    private readonly ComboBox _resourceKind=new(){DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
    private readonly ComboBox _resourceType=new(){DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
    private readonly Label _resourceInfo=new(){Dock=DockStyle.Fill,ForeColor=Color.Wheat,AutoEllipsis=true};
    private readonly Button _resourceDestination=new(){Text="Route here",Dock=DockStyle.Fill,FlatStyle=FlatStyle.Flat,ForeColor=Color.Wheat,Enabled=false};
    private CompanionResourceNode? _selectedResource;
    private sealed record ResourceChoice(uint Id,string Name){public override string ToString()=>Name;}
    private sealed record Choice(CompanionMap Map)
    {
        public override string ToString() => (Map.Key.StartsWith('w')?"World · ":Map.Key.StartsWith('z')?"Region · ":"Detail · ")+Map.Name;
    }
    public MapPane(CompanionClient api,Action<Exception>? error=null)
    {
        _api=api;_error=error;Dock=DockStyle.Fill;BackColor=Color.FromArgb(12,27,34);
        _toolbar.Renderer=new ToolStripProfessionalRenderer(new CompanionStripColors());
        var layout=new SmoothTable{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Margin=Padding.Empty};
        layout.ColumnStyles.Add(new(SizeType.Percent,100));
        layout.RowStyles.Add(new(SizeType.Absolute,38));layout.RowStyles.Add(new(SizeType.Absolute,28));
        layout.RowStyles.Add(new(SizeType.Percent,100));layout.RowStyles.Add(new(SizeType.Absolute,24));
        _selector.Width=250;_selector.Margin=Padding.Empty;
        _toolbar.Items.Add(new ToolStripControlHost(_selector){AutoSize=false,Size=new Size(250,28),Margin=new Padding(0,0,10,0)});
        AddTool("My position",MyPosition);
        _planner=AddTool("Route planner",()=>ShowPlanner(_workspace.Panel2Collapsed));_planner.CheckOnClick=false;
        var layers=new ToolStripDropDownButton();Caption(layers,"Layers");
        var routes=new ToolStripMenuItem{CheckOnClick=true,Checked=false};Caption(routes,"All routes");
        routes.CheckedChanged+=(_,_)=>{_map.ShowRoutes=routes.Checked;_map.Invalidate();};
        var players=new ToolStripMenuItem{CheckOnClick=true,Checked=true};Caption(players,"Players");
        players.CheckedChanged+=(_,_)=>{_map.ShowPlayers=players.Checked;_map.Invalidate();};
        layers.DropDownItems.AddRange([routes,players]);layers.DropDown.BackColor=Color.FromArgb(21,45,52);_toolbar.Items.Add(layers);
        var resources=new ToolStripMenuItem{CheckOnClick=true};Caption(resources,"Resources");layers.DropDownItems.Add(resources);
        resources.CheckedChanged+=async(_,_)=>{_showResources=resources.Checked;_resourcePanel.Visible=resources.Checked;if(resources.Checked)await LoadResources();ApplyResources();};
        layout.Controls.Add(_toolbar,0,0);_breadcrumb.Margin=Padding.Empty;layout.Controls.Add(_breadcrumb,0,1);
        _workspace.Margin=Padding.Empty;_workspace.Panel2.BackColor=Color.FromArgb(21,45,52);_workspace.Panel1.Controls.Add(_map);
        layout.Controls.Add(_workspace,0,2);_hint.Margin=new Padding(0,4,0,0);_hint.Font=new Font("Segoe UI",9);layout.Controls.Add(_hint,0,3);
        var planner=new SmoothTable{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Padding=new Padding(12),Margin=Padding.Empty};
        planner.ColumnStyles.Add(new(SizeType.Percent,100));
        foreach(var h in new[]{32,34,34,30})planner.RowStyles.Add(new(SizeType.Absolute,h));planner.RowStyles.Add(new(SizeType.Percent,100));
        var title=new Label{Text="Route planner",ForeColor=Color.Wheat,Font=new Font("Segoe UI",12,FontStyle.Bold),Dock=DockStyle.Fill};planner.Controls.Add(title,0,0);
        var pickers=new SmoothTable{Dock=DockStyle.Fill,ColumnCount=2,Margin=Padding.Empty};pickers.ColumnStyles.Add(new(SizeType.Percent,50));pickers.ColumnStyles.Add(new(SizeType.Percent,50));
        var start=Add(pickers,"Set start",()=>{_pickMode=1;_hint.Text="Click the starting point on the map.";});
        var destination=Add(pickers,"Set destination",()=>{_pickMode=2;_hint.Text="Click the destination on the map.";});
        start.Dock=destination.Dock=DockStyle.Fill;planner.Controls.Add(pickers,0,1);
        var clear=Add(planner,"Clear route",ClearRoute);clear.Dock=DockStyle.Fill;planner.SetCellPosition(clear,new TableLayoutPanelCellPosition(0,2));
        planner.Controls.Add(_transport,0,3);_transport.CheckedChanged+=(_,_)=>_ = Recalculate();planner.Controls.Add(_directions,0,4);_workspace.Panel2.Controls.Add(planner);
        var zoom=new SmoothFlow{FlowDirection=FlowDirection.TopDown,WrapContents=false,Size=new Size(38,116),BackColor=Color.FromArgb(21,45,52),Padding=new Padding(3),Margin=Padding.Empty};
        foreach(var (glyph,tip,action) in new (string,string,Action)[]{("+","Zoom in",()=>_map.Zoom(1.25f)),("−","Zoom out",()=>_map.Zoom(.8f)),("□","Fit map",()=>_map.ResetView())})
        {var button=Add(zoom,glyph,action);button.AutoSize=false;button.Size=new Size(32,32);button.Margin=new Padding(0,0,0,4);_zoomTips.Add((button,tip));_tips.SetToolTip(button,UiText.T(tip));}
        _map.Controls.Add(zoom);_map.Resize+=(_,_)=>zoom.Location=new Point(Math.Max(0,_map.Width-zoom.Width-12),12);
        var resourceLayout=new SmoothTable{Dock=DockStyle.Fill,ColumnCount=1,RowCount=7};
        resourceLayout.ColumnStyles.Add(new(SizeType.Percent,100));
        foreach(var h in new[]{26,32,32,32,32,104,36})resourceLayout.RowStyles.Add(new(SizeType.Absolute,h));
        resourceLayout.Controls.Add(new Label{Text="RESOURCE ATLAS",ForeColor=Color.Wheat,AutoSize=true},0,0);
        resourceLayout.Controls.Add(_resourceKind,0,1);resourceLayout.Controls.Add(_resourceCategory,0,2);resourceLayout.Controls.Add(_resourceType,0,3);
        resourceLayout.Controls.Add(new Label{Text="▲ Trees   ◆ Mining   ● Plants / Marine",ForeColor=Color.White,Dock=DockStyle.Fill},0,4);
        resourceLayout.Controls.Add(_resourceInfo,0,5);resourceLayout.Controls.Add(_resourceDestination,0,6);
        _resourcePanel.Controls.Add(resourceLayout);_map.Controls.Add(_resourcePanel);_resourcePanel.Location=new Point(12,12);
        _resourceCategory.Items.AddRange(new[]{"All resources","Trees","Mining","Plants","Marine"});_resourceCategory.SelectedIndex=0;
        _resourceKind.Items.AddRange(new[]{"All resource kinds","Standard resources","Special resources","Quest-tagged resources"});_resourceKind.SelectedIndex=0;
        _resourceKind.SelectedIndexChanged+=(_,_)=>PopulateTypes();
        _resourceCategory.SelectedIndexChanged+=(_,_)=>PopulateTypes();_resourceType.SelectedIndexChanged+=(_,_)=>ApplyResources();
        _resourceDestination.Click+=async(_,_)=>
        {
            if(_selectedResource is not {} resource)return;
            _map.Finish=new(resource.X,resource.Y);
            var me=_map.Markers.FirstOrDefault(m=>m.Mine&&m.World==resource.World);
            if(me is not null)_map.Start=new(me.X,me.Y);
            ShowPlanner(true);if(_map.Start is null){_pickMode=1;_hint.Text=UiText.T("Click the starting point on the map.");}
            await Recalculate();
        };
        _map.ResourcePicked+=resource=>
        {
            _selectedResource=resource;_resourceDestination.Enabled=true;
            var type=_map.ResourceTypes.GetValueOrDefault(resource.TemplateId);
            _resourceInfo.Text=$"{type?.Name} · {UiText.T(type?.Kind??"Standard")}\nX {resource.X:N0} · Y {resource.Y:N0}\n{UiText.T(type?.Note is {Length:>0} ? type.Note : "Potential location · Harvest readiness unknown")}";
        };
        Controls.Add(layout);
        _selector.SelectedIndexChanged+=async(_,_)=>{if(!_preview&&_selector.SelectedItem is Choice c)await LoadMap(c.Map);};
        _map.PointPicked+=point=>{if(_pickMode==0){Detail(point);return;}if(_pickMode==1)_map.Start=point;else _map.Finish=point;_pickMode=0;_ = Recalculate();};
        _map.DetailRequested+=Detail;_map.ZoomDetailRequested+=Detail;_map.ZoomParentRequested+=_=>ParentMap();
        _map.HoverPoint+=point=>{if(_pickMode==0)_hint.Text=UiText.F($"X {point.X:N1} · Y {point.Y:N1} | Click/wheel: detail levels · Drag: pan");};
        ReloadLanguage();
    }
    private void Caption(ToolStripItem item,string text){_captions.Add((item,text));item.ForeColor=Color.Wheat;item.Text=UiText.T(text);}
    private ToolStripButton AddTool(string text,Action action)
    {var b=new ToolStripButton{DisplayStyle=ToolStripItemDisplayStyle.Text,Margin=new Padding(4,0,4,0),Padding=new Padding(6,0,6,0)};Caption(b,text);b.Click+=(_,_)=>action();_toolbar.Items.Add(b);return b;}
    private static Button Add(Control parent,string text,Action action)
    {
        var b=new Button{Text=text,AutoSize=true,FlatStyle=FlatStyle.Flat,ForeColor=Color.Wheat,BackColor=Color.FromArgb(21,45,52),UseMnemonic=false,Margin=new Padding(0,0,5,0),Padding=new Padding(4,0,4,0),MinimumSize=new Size(0,25),Cursor=Cursors.Hand};
        b.Click+=(_,_)=>action();parent.Controls.Add(b);return b;
    }
    private void ShowPlanner(bool visible)
    {
        _workspace.Panel2Collapsed=!visible;_planner.Checked=visible;
        if(visible&&_workspace.Width>540)_workspace.SplitterDistance=Math.Max(260,_workspace.Width-285);
    }
    private void ClearRoute()
    {_planGeneration++;_map.Start=_map.Finish=null;_map.Plan=null;_directions.Items.Clear();_pickMode=0;_map.Invalidate();}
    internal void ReloadLanguage(){foreach(var (item,source) in _captions)item.Text=UiText.T(source);foreach(var (control,source) in _zoomTips)_tips.SetToolTip(control,UiText.T(source));}
    private async Task LoadResources()
    {
        if(_resources is not null||_resourcesLoading||_preview)return;
        _resourcesLoading=true;_resourceInfo.Text=UiText.T("Loading resource locations …");
        try
        {
            var result=await _api.Resources(_lifetime.Token);if(IsDisposed)return;
            _resources=result;_map.ResourceTypes=result.Types.ToDictionary(t=>t.Id);PopulateTypes();
            _resourceInfo.Text=UiText.F($"{result.Nodes.Length:N0} potential locations\nHarvest readiness is not monitored.");
        }
        catch(Exception ex) when(ex is HttpRequestException or TaskCanceledException or InvalidOperationException or UnauthorizedAccessException)
        {if(!IsDisposed){_resourceInfo.Text=UiText.T("Resource atlas unavailable. Toggle the layer to retry.");if(ex is UnauthorizedAccessException)_error?.Invoke(ex);}}
        finally{_resourcesLoading=false;}
    }
    private void PopulateTypes()
    {
        var selected=(_resourceType.SelectedItem as ResourceChoice)?.Id??0;
        _resourceType.BeginUpdate();_resourceType.Items.Clear();_resourceType.Items.Add(new ResourceChoice(0,"All types"));
        var category=_resourceCategory.SelectedIndex==0?null:_resourceCategory.SelectedItem?.ToString();
        foreach(var type in (_resources?.Types??[]).Where(t=>(category is null||t.Category==category)&&MatchesKind(t)).OrderBy(t=>t.Name))_resourceType.Items.Add(new ResourceChoice(type.Id,type.Name));
        _resourceType.SelectedIndex=Math.Max(0,_resourceType.Items.Cast<ResourceChoice>().ToList().FindIndex(c=>c.Id==selected));
        _resourceType.EndUpdate();ApplyResources();
    }
    internal void PreviewResources(CompanionResourceCatalog catalog)
    {
        _resources=catalog;_map.ResourceTypes=catalog.Types.ToDictionary(t=>t.Id);_showResources=true;_resourcePanel.Visible=true;
        PopulateTypes();_resourceInfo.Text=UiText.T("Potential location · Harvest readiness unknown");
    }
    private void ApplyResources()
    {
        if(IsDisposed)return;
        var id=(_resourceType.SelectedItem as ResourceChoice)?.Id??0;
        var category=_resourceCategory.SelectedIndex==0?null:_resourceCategory.SelectedItem?.ToString();
        var ids=(_resources?.Types??[]).Where(t=>(id==0||t.Id==id)&&(category is null||t.Category==category)&&MatchesKind(t)).Select(t=>t.Id).ToHashSet();
        _map.Resources=_showResources?(_resources?.Nodes??[]).Where(n=>ids.Contains(n.TemplateId)).ToArray():[];
        _selectedResource=null;_resourceDestination.Enabled=false;_map.SelectedResource=0;_map.Invalidate();
        if(_showResources&&_resources is not null)_resourceInfo.Text=UiText.F($"{_map.Resources.Length:N0} potential locations\nHarvest readiness is not monitored.");
    }
    private bool MatchesKind(CompanionResourceType type)=>_resourceKind.SelectedIndex switch{1=>type.Kind=="Standard",2=>type.Kind=="Special",3=>type.Kind=="Quest",_=>true};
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
        else _hint.Text=$"{_map.Map.Name}: highest available original detail level.";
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
        _hint.Text=$"{_map.Map.Name} · {_map.Map.ImageWidth}×{_map.Map.ImageHeight} · {CompanionMapNavigation.Children(_atlas.Maps,_map.Map).Length} detail maps";
    }
    private void MyPosition()
    {
        var me=_map.Markers.FirstOrDefault(m=>m.Mine);
        if(me is null){_hint.Text="No owned character is online in a public world.";return;}
        var point=new CompanionPoint(me.X,me.Y);
        var map=_atlas?.Maps.Where(m=>m.World==me.World&&CompanionMapNavigation.Contains(m,point)).OrderBy(m=>m.Width*m.Height).FirstOrDefault();
        if(map is not null)Select(map);ShowPlanner(true);_map.Start=point;_pickMode=2;_ = Recalculate();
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
            _selectedResource=null;_resourceDestination.Enabled=false;_map.SelectedResource=0;
            _map.Map=map;_map.Texture=image;_map.ResetView();Breadcrumb();
        }
        catch(Exception ex) when(ex is HttpRequestException or UnauthorizedAccessException or TaskCanceledException)
        {if(!IsDisposed)_hint.Text=ex.Message;}
    }
    private async Task Recalculate()
    {
        var generation=++_planGeneration;
        if(_atlas is null||_map.Map is null||_map.Start is null||_map.Finish is null)
        {_map.Plan=null;_map.Invalidate();_hint.Text=_map.Start is null?"Begin with Set start.":"Choose a destination with Set destination.";return;}
        var world=_map.Map.World;var start=_map.Start;var finish=_map.Finish;var useTransport=_transport.Checked;var atlas=_atlas;
        _directions.Items.Clear();_directions.Items.Add("Calculating street route …");
        try
        {
            var result=await Task.Run(()=>CompanionRoutePlanner.Plan(world,start,finish,atlas.Routes,useTransport,atlas.Streets??[]));
            if(IsDisposed||generation!=_planGeneration)return;
            _map.Plan=result;_directions.Items.Clear();
            if(result.Legs.Length>0)
            {
                _directions.Items.Add($"{result.Meters/1000:N2} km · about {Math.Ceiling(result.Seconds/60):N0} min including estimated boarding time");
                foreach(var leg in result.Legs)_directions.Items.Add($"{leg.Mode} · {leg.Meters:N0} m · {Math.Ceiling(leg.Seconds/60):N0} min");
            }
            _directions.Items.Add(result.Message);_map.Invalidate();
        }
        catch(Exception ex){if(!IsDisposed&&generation==_planGeneration)_directions.Items.Add("Route unavailable: "+ex.Message);}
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
    internal void Preview(CompanionAtlas atlas,Image image,string mapKey="z9")
    {
        _preview=true;_atlas=atlas;_map.Map=atlas.Maps.Single(m=>m.Key==mapKey);_map.Texture=image;_map.Routes=atlas.Routes;_map.AtlasMaps=atlas.Maps;_map.ShowRoutes=true;
        foreach(var m in atlas.Maps)_selector.Items.Add(new Choice(m));_selector.SelectedItem=_selector.Items.Cast<Choice>().Single(c=>c.Map.Key==mapKey);
        if(mapKey!="z9"){Breadcrumb();return;}
        Breadcrumb();var candidates=(atlas.Streets??[]).Where(s=>s.World==_map.Map.World).SelectMany(s=>s.Points).Where(p=>CompanionMapNavigation.Contains(_map.Map,p)).ToArray();
        CompanionPoint Nearby(double x,double y){var p=new CompanionPoint(_map.Map.X+_map.Map.Width*x,_map.Map.Y+_map.Map.Height*y);return candidates.OrderBy(q=>CompanionRoutePlanner.Distance(p,q)).FirstOrDefault()??p;}
        _map.Start=Nearby(.3,.4);_map.Finish=Nearby(.7,.6);
        _map.Plan=CompanionRoutePlanner.Plan(_map.Map.World,_map.Start,_map.Finish,atlas.Routes,true,atlas.Streets??[]);
        foreach(var leg in _map.Plan.Legs)_directions.Items.Add($"{leg.Mode} · {leg.Meters:N0} m");
        _directions.Items.Add(_map.Plan.Message);
    }
    protected override void Dispose(bool disposing){if(disposing){_lifetime.Cancel();_tips.Dispose();foreach(var image in _images.Values)image.Dispose();}base.Dispose(disposing);}
}
