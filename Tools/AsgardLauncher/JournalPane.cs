using Asgard.Companion;

namespace AsgardLauncher;

internal sealed class JournalPane : UserControl
{
    private static readonly Color Ink=Color.FromArgb(12,27,34), Surface=Color.FromArgb(21,45,52),
        Gold=Color.FromArgb(222,191,131), Muted=Color.FromArgb(151,178,181), Paper=Color.FromArgb(233,239,230);
    private readonly CompanionClient _api;
    private readonly Action<Exception> _error;
    private readonly bool _preview;
    private readonly TextBox _search=new(){PlaceholderText="Search items or enter an ID",Width=255};
    private readonly ComboBox _category=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=170};
    private readonly CheckBox _craftable=new(){Text="Craftable only",Checked=true,AutoSize=true};
    private readonly CheckBox _internal=new(){Text="Include internal entries",AutoSize=true};
    private readonly SmoothGrid _grid=new();
    private readonly FlowLayoutPanel _detail=new SmoothFlow(){Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(20)};
    private readonly Label _count=new(){AutoSize=true,ForeColor=Muted,Padding=new Padding(12,8,0,0)};
    private readonly Button _previous=ActionButton("‹ Previous"),_next=ActionButton("Next ›"),_back=ActionButton("← Back");
    private readonly Dictionary<uint,Image> _icons=new();
    private readonly Queue<uint> _iconOrder=new();
    private readonly List<Image> _rowImages=[];
    private readonly Stack<uint> _history=new();
    private readonly SemaphoreSlim _iconGate=new(6);
    private readonly CancellationTokenSource _lifetime=new();
    private readonly System.Windows.Forms.Timer _searchTimer=new(){Interval=350};
    private CompanionItemDetail? _current;
    private Dictionary<uint,CompanionItem> _related=[];
    private int _page=1,_total,_queryGeneration,_detailGeneration;
    private bool _ready,_usedIn;
    private const int PageSize=50;
    public JournalPane(CompanionClient api,Action<Exception> error,bool preview=false)
    {
        _api=api;_error=error;_preview=preview;Dock=DockStyle.Fill;BackColor=Ink;ForeColor=Paper;DoubleBuffered=true;
        _search.ForeColor=Ink;_search.BackColor=Paper;_category.ForeColor=Ink;_category.BackColor=Paper;
        StyleCombo(_category);
        var root=new SmoothTable(){Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Margin=Padding.Empty};
        root.ColumnStyles.Add(new(SizeType.Percent,100));
        foreach(var style in new[]{new RowStyle(SizeType.Absolute,64),new RowStyle(SizeType.Absolute,48),new RowStyle(SizeType.Percent,100),new RowStyle(SizeType.Absolute,42)})root.RowStyles.Add(style);
        var title=TextLabel("Item journal",23,Gold);title.Dock=DockStyle.Top;
        var heading=new SmoothPanel(){Dock=DockStyle.Fill};heading.Controls.Add(title);
        var subtitle=TextLabel("Discover crafting recipes, trace materials and explore what an item can become.",10,Muted);subtitle.Dock=DockStyle.Bottom;heading.Controls.Add(subtitle);root.Controls.Add(heading,0,0);
        var filters=new SmoothFlow(){Dock=DockStyle.Fill,WrapContents=false,Padding=new Padding(0,8,0,0)};
        _category.Items.AddRange(new object[]{"All categories","Weapons","Armor","Accessories","Materials","Tools","Ships & vehicles","Mounts & pets","Housing & decor","Designs","Enhancements","Trade packs","Other"});_category.SelectedIndex=0;
        filters.Controls.AddRange([_search,_category,_craftable,_internal]);
        foreach(Control control in filters.Controls){control.Margin=new Padding(0,0,14,0);control.Font=new Font("Segoe UI",10);}
        root.Controls.Add(filters,0,1);
        var split=new SplitContainer(){Size=new Size(1000,550),Dock=DockStyle.Fill,BackColor=Surface,SplitterWidth=6,Panel1MinSize=340,Panel2MinSize=360};
        split.Size=new Size(1000,550);split.SplitterDistance=460;
        _grid.Dock=DockStyle.Fill;_grid.BackgroundColor=Ink;_grid.BorderStyle=BorderStyle.None;
        _grid.ReadOnly=true;_grid.AllowUserToAddRows=false;_grid.AllowUserToDeleteRows=false;_grid.RowHeadersVisible=false;
        _grid.MultiSelect=false;_grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;_grid.EnableHeadersVisualStyles=false;
        _grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;_grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
        _grid.GridColor=Surface;_grid.RowTemplate.Height=64;_grid.ColumnHeadersHeight=35;
        _grid.DefaultCellStyle=new(){BackColor=Ink,ForeColor=Paper,SelectionBackColor=Color.FromArgb(43,70,75),SelectionForeColor=Color.White,Font=new Font("Segoe UI",10),Padding=new Padding(6)};
        _grid.ColumnHeadersDefaultCellStyle=new(){BackColor=Surface,ForeColor=Gold,Font=new Font("Segoe UI",9,FontStyle.Bold)};
        _grid.Columns.Add(new DataGridViewImageColumn(){Name="Icon",HeaderText="",Width=58,AutoSizeMode=DataGridViewAutoSizeColumnMode.None,ImageLayout=DataGridViewImageCellLayout.Zoom,DefaultCellStyle=new(){NullValue=null,Padding=new Padding(7)}});
        _grid.Columns.Add("Name","Item");_grid.Columns[1].FillWeight=230;
        _grid.Columns.Add("Category","Category");_grid.Columns[2].FillWeight=95;
        _grid.Columns.Add("Recipes","Crafts");_grid.Columns[3].FillWeight=65;
        foreach(DataGridViewColumn column in _grid.Columns)column.SortMode=DataGridViewColumnSortMode.NotSortable;
        split.Panel1.Controls.Add(_grid);split.Panel2.Controls.Add(_detail);root.Controls.Add(split,0,2);
        var pager=new SmoothFlow(){Dock=DockStyle.Fill,WrapContents=false,Padding=new Padding(0,4,0,0)};
        pager.Controls.AddRange([_previous,_next,_count]);root.Controls.Add(pager,0,3);Controls.Add(root);
        _detail.SizeChanged+=(_,_)=>ResizeDetail();
        _search.TextChanged+=(_,_)=>{_searchTimer.Stop();_searchTimer.Start();};
        _search.KeyDown+=async(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;_searchTimer.Stop();_page=1;await Search();}};
        _searchTimer.Tick+=async(_,_)=>{_searchTimer.Stop();_page=1;await Search();};
        _category.SelectedIndexChanged+=async(_,_)=>{if(_ready){_page=1;await Search();}};
        _craftable.CheckedChanged+=async(_,_)=>{if(_ready){_page=1;await Search();}};
        _internal.CheckedChanged+=async(_,_)=>{if(_ready){_page=1;await Search();}};
        _previous.Click+=async(_,_)=>{if(_page>1){_page--;await Search();}};
        _next.Click+=async(_,_)=>{if(_page*PageSize<_total){_page++;await Search();}};
        _grid.SelectionChanged+=async(_,_)=>{if(_ready&&_grid.CurrentRow?.Tag is CompanionItem item)await Open(item.Id);};
        _ready=true;ShowHint("Choose an item", "Select any item to see its recipes, ingredients and crafting uses.");
    }
    public Task LoadItems()=>Search();
    internal Task OpenItem(uint id)=>Open(id);
    internal async Task ReloadLanguage()
    {
        var id=_current?.Item.Id;var history=_history.Reverse().ToArray();
        await Search();if(IsDisposed)return;
        if(id is { } itemId)await Open(itemId,false);
        foreach(var old in history)_history.Push(old);
        RenderDetail();
    }
    private async Task Search()
    {
        if(_preview)return;
        var generation=++_queryGeneration;
        try
        {
            var result=await _api.Items(new(_search.Text.Trim(),_page,PageSize,Category:_category.SelectedIndex==0?"all":_category.SelectedItem?.ToString()??"all",Craftable:_craftable.Checked,IncludeInternal:_internal.Checked));
            if(IsDisposed||generation!=_queryGeneration)return;
            Display(result);
            await LoadRowIcons(generation);
        }
        catch(Exception ex) when(ex is HttpRequestException or TaskCanceledException or InvalidOperationException or UnauthorizedAccessException)
        {if(!IsDisposed&&generation==_queryGeneration)_error(ex);}
    }
    internal void Display(CompanionPage<CompanionItem> page)
    {
        _ready=false;_detailGeneration++;_current=null;_history.Clear();
        _grid.Rows.Clear();foreach(var image in _rowImages)image.Dispose();_rowImages.Clear();
        foreach(var item in page.Entries){var i=_grid.Rows.Add(null,item.Name,item.Category,item.RecipeCount==0?"—":item.RecipeCount.ToString());_grid.Rows[i].Tag=item;}
        _grid.ClearSelection();_grid.CurrentCell=null;
        _total=page.Total;_page=page.Page;
        _previous.Enabled=_page>1;_next.Enabled=_page*PageSize<_total;
        _count.Text=$"{page.Total:N0} items · Page {_page} / {Math.Max(1,(_total+PageSize-1)/PageSize)}";
        ShowHint(page.Entries.Length==0?"No matching items":"Choose an item",page.Entries.Length==0?"Try a different name, item ID or filter.":"Select an item to inspect recipes and explore its materials.");
        _ready=true;
    }
    private async Task LoadRowIcons(int generation)
    {
        await Task.WhenAll(_grid.Rows.Cast<DataGridViewRow>().Select(async row=>
        {
            var item=(CompanionItem)row.Tag!;var image=await Icon(item.IconId);
            if(image is null)return;
            if(IsDisposed||generation!=_queryGeneration){image.Dispose();return;}
            _rowImages.Add(image);row.Cells[0].Value=image;
        }));
    }
    private async Task<Image?> Icon(uint id)
    {
        if(id==0||IsDisposed)return null;
        if(_icons.TryGetValue(id,out var cached))return new Bitmap(cached);
        if(_preview)return null;
        await _iconGate.WaitAsync();
        try
        {
            if(IsDisposed)return null;
            if(_icons.TryGetValue(id,out cached))return new Bitmap(cached);
            var image=await _api.Icon(id);if(image is null)return null;
            if(IsDisposed){image.Dispose();return null;}
            if(_icons.Count>=256){var oldest=_iconOrder.Dequeue();_icons[oldest].Dispose();_icons.Remove(oldest);}
            _icons[id]=image;_iconOrder.Enqueue(id);return new Bitmap(image);
        }
        catch(Exception ex) when(ex is HttpRequestException or TaskCanceledException){return null;}
        finally{_iconGate.Release();}
    }
    private async Task Open(uint id,bool remember=true)
    {
        if(_preview)return;
        var generation=++_detailGeneration;
        try
        {
            var detail=await _api.Item(id);
            if(IsDisposed||generation!=_detailGeneration)return;
            if(remember&&_current is not null&&_current.Item.Id!=id)_history.Push(_current.Item.Id);
            _current=detail;_related=detail.RelatedItems.Append(detail.Item).DistinctBy(x=>x.Id).ToDictionary(x=>x.Id);
            _usedIn=false;RenderDetail();
        }
        catch(Exception ex) when(ex is HttpRequestException or TaskCanceledException or InvalidOperationException or UnauthorizedAccessException)
        {if(!IsDisposed&&generation==_detailGeneration)_error(ex);}
    }
    internal void PreviewDetail(CompanionItemDetail detail,string? iconDirectory)
    {
        if(iconDirectory is not null)foreach(var item in detail.RelatedItems.Append(detail.Item).Concat(_grid.Rows.Cast<DataGridViewRow>().Select(r=>(CompanionItem)r.Tag!)).DistinctBy(i=>i.IconId))
        {
            var path=Path.Combine(iconDirectory,item.IconId+".png");
            if(item.IconId!=0&&File.Exists(path)){using var source=Image.FromFile(path);_icons[item.IconId]=new Bitmap(source);_iconOrder.Enqueue(item.IconId);}
        }
        foreach(DataGridViewRow row in _grid.Rows)if(_icons.TryGetValue(((CompanionItem)row.Tag!).IconId,out var icon)){var image=new Bitmap(icon);_rowImages.Add(image);row.Cells[0].Value=image;}
        _current=detail;_related=detail.RelatedItems.Append(detail.Item).DistinctBy(i=>i.Id).ToDictionary(i=>i.Id);RenderDetail();
    }
    private void RenderDetail()
    {
        if(_current is null)return;var detail=_current;ClearDetail();
        if(_history.Count>0){var back=ActionButton("← Back to item");
            back.Click+=async(_,_)=>{if(_history.TryPop(out var id))await Open(id,false);};_detail.Controls.Add(back);}
        var header=new SmoothPanel(){Height=85,Margin=new Padding(0,18,0,8)};
        var picture=Picture(64);picture.Location=new Point(0,4);header.Controls.Add(picture);SetPicture(picture,detail.Item.IconId);
        var title=TextLabel(detail.Item.Name,18,Gold);title.AutoSize=false;title.Location=new Point(82,0);title.Height=56;
        title.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;header.Controls.Add(title);
        header.SizeChanged+=(_,_)=>title.Width=Math.Max(120,header.Width-85);
        var type=TextLabel($"{UiText.T(detail.Item.Category)} · Item #{detail.Item.Id}",10,Muted);type.Location=new Point(82,61);header.Controls.Add(type);_detail.Controls.Add(header);
        AddText($"Required level {detail.Item.RequiredLevel}   ·   Item level {detail.Item.Level}   ·   Stack {detail.Item.StackSize:N0}\n{UiText.T(detail.Item.Binding)}   ·   {UiText.T(detail.Item.Sellable?"Vendor sale allowed":"Cannot be sold to vendors")}",10,Muted);
        if(detail.Item.Internal)AddText("Internal entry or English name unavailable. Hidden from normal browsing.",10,Gold);
        if(detail.Description.Length>0)
        {
            var link=new LinkLabel(){Text="Read item description ›",AutoSize=true,LinkColor=Gold,ActiveLinkColor=Paper,Margin=new Padding(0,0,0,4)};
            link.LinkClicked+=(_,_)=>{using var dialog=new Form(){Text=detail.Item.Name,Size=new Size(650,420),StartPosition=FormStartPosition.CenterParent,BackColor=Ink};
                dialog.Controls.Add(new TextBox(){Text=detail.Description,Multiline=true,ReadOnly=true,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Vertical,BackColor=Surface,ForeColor=Paper,BorderStyle=BorderStyle.None,Font=new Font("Segoe UI",11)});UiText.Attach(dialog);dialog.ShowDialog(this);};
            _detail.Controls.Add(link);
        }
        var tabs=new SmoothFlow(){Height=43,Margin=new Padding(0,18,0,5),WrapContents=false};
        var craft=ActionButton($"Crafting ({detail.Recipes.Length})",!_usedIn);craft.Width=165;
        var uses=ActionButton($"Used in ({detail.UsedIn.Length})",_usedIn);uses.Width=165;
        craft.Click+=(_,_)=>{_usedIn=false;RenderDetail();};uses.Click+=(_,_)=>{_usedIn=true;RenderDetail();};tabs.Controls.AddRange([craft,uses]);_detail.Controls.Add(tabs);
        var recipes=_usedIn?detail.UsedIn:detail.Recipes;
        if(recipes.Length==0){AddText(_usedIn?"No crafting uses are recorded for this item.":"No direct crafting recipe is recorded for this item. Designs, loot, quests and shop acquisition are separate sources.",11,Muted);ResizeDetail();return;}
        var select=new ComboBox(){DropDownStyle=ComboBoxStyle.DropDownList,Height=35,ForeColor=Ink,BackColor=Paper,Font=new Font("Segoe UI",10),Margin=new Padding(0,8,0,10)};
        StyleCombo(select);
        foreach(var recipe in recipes)select.Items.Add(new RecipeChoice(recipe));
        var batchRow=new SmoothFlow(){Height=34,Margin=new Padding(0,0,0,12)};
        var batches=new NumericUpDown(){Minimum=1,Maximum=9999,Value=1,Width=85,ForeColor=Ink,BackColor=Paper,Font=new Font("Segoe UI",11)};
        batchRow.Controls.Add(TextLabel("Crafting batches",10,Muted));batchRow.Controls.Add(batches);
        var content=new SmoothFlow(){FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,Margin=Padding.Empty};
        _detail.Controls.Add(select);_detail.Controls.Add(batchRow);_detail.Controls.Add(content);
        void ShowRecipe()
        {
            foreach(Control c in content.Controls.Cast<Control>().ToArray())c.Dispose();content.Controls.Clear();
            if(select.SelectedItem is not RecipeChoice choice)return;var recipe=choice.Recipe;var count=(long)batches.Value;
            AddTo(content,TextLabel($"{recipe.Profession} · Proficiency {recipe.Proficiency:N0}\n{recipe.Workbench}\nBase labor {(long)recipe.Labor*count:N0} · Base time {recipe.CastMilliseconds*count/1000d:N1}s"+(recipe.RecommendedLevel>0?$" · Suggested level {recipe.RecommendedLevel}":""),11,Gold));
            AddTo(content,TextLabel("MATERIALS",9,Muted));
            foreach(var material in recipe.Materials)AddIngredient(content,material,count);
            if(recipe.Materials.Length==0)AddTo(content,TextLabel("No material rows are recorded.",10,Muted));
            AddTo(content,TextLabel("RESULTS",9,Muted));
            foreach(var product in recipe.Products)AddIngredient(content,product,count,true);
            if(recipe.Note.Length>0)AddTo(content,TextLabel(recipe.Note,10,Gold));
            AddTo(content,TextLabel("Base values from the gameplay catalog. Character proficiency, buffs and in-game conditions may change effective costs or availability.",9,Muted));
            ResizeDetail();
        }
        select.SelectedIndexChanged+=(_,_)=>ShowRecipe();batches.ValueChanged+=(_,_)=>ShowRecipe();select.SelectedIndex=0;ResizeDetail();
    }
    private void AddIngredient(FlowLayoutPanel parent,CompanionIngredient ingredient,long batches,bool product=false)
    {
        _related.TryGetValue(ingredient.ItemId,out var item);
        var row=new SmoothPanel(){Height=57,Margin=new Padding(0,0,0,5),BackColor=Surface,Cursor=Cursors.Hand};
        var icon=Picture(40);icon.Location=new Point(8,8);row.Controls.Add(icon);SetPicture(icon,item?.IconId??0);
        var name=TextLabel($"{ingredient.Amount*batches:N0} × {item?.Name??$"Item #{ingredient.ItemId}"}",10,Paper);
        name.AutoSize=false;name.Location=new Point(58,5);name.Height=27;name.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;row.Controls.Add(name);
        var hint=TextLabel(product?$"{UiText.T("View item ›")}   {(ingredient.Grade>0?$"Grade {ingredient.Grade} · ":"")}{(ingredient.Rate!=100?$"Catalog rate {ingredient.Rate}":"")}":"Explore this material and its own recipes ›",9,Muted);hint.Location=new Point(58,32);row.Controls.Add(hint);
        row.SizeChanged+=(_,_)=>name.Width=Math.Max(100,row.Width-68);
        foreach(Control control in row.Controls)control.Click+=async(_,_)=>await Open(ingredient.ItemId);
        row.Click+=async(_,_)=>await Open(ingredient.ItemId);AddTo(parent,row);
    }
    private async void SetPicture(PictureBox picture,uint id)
    {
        try{var image=await Icon(id);if(picture.IsDisposed){image?.Dispose();return;}picture.Image=image;}
        catch(UnauthorizedAccessException ex){if(!IsDisposed)_error(ex);}
    }
    private static PictureBox Picture(int size)
    {var p=new PictureBox(){Size=new Size(size,size),SizeMode=PictureBoxSizeMode.Zoom,BackColor=Surface};p.Disposed+=(_,_)=>p.Image?.Dispose();return p;}
    private static void StyleCombo(ComboBox combo)
    {
        UiText.StyleCombo(combo);
    }
    private void ResizeDetail()
    {
        var width=Math.Max(300,_detail.ClientSize.Width-_detail.Padding.Horizontal-SystemInformation.VerticalScrollBarWidth);
        foreach(Control child in _detail.Controls){child.Width=width;if(child is Label label)label.MaximumSize=new Size(width,0);
            if(child is FlowLayoutPanel flow&&flow.FlowDirection==FlowDirection.TopDown)foreach(Control nested in flow.Controls){nested.Width=width;if(nested is Label l)l.MaximumSize=new Size(width,0);}}
    }
    private static void AddTo(FlowLayoutPanel parent,Control c){c.Width=Math.Max(300,parent.Width);if(c is Label label)label.MaximumSize=new Size(c.Width,0);parent.Controls.Add(c);}
    private void AddText(string text,float size,Color color)=>_detail.Controls.Add(TextLabel(text,size,color));
    private void ShowHint(string title,string text){ClearDetail();AddText(title,19,Gold);AddText(text,11,Muted);ResizeDetail();}
    private void ClearDetail(){foreach(Control c in _detail.Controls.Cast<Control>().ToArray())c.Dispose();_detail.Controls.Clear();_detail.AutoScrollPosition=Point.Empty;}
    private static Label TextLabel(string text,float size,Color color)=>new(){Text=text,AutoSize=true,ForeColor=color,Font=new Font("Segoe UI",size),Margin=new Padding(0,0,0,12),UseMnemonic=false};
    private static Button ActionButton(string text,bool primary=false)=>new(){Text=text,Width=110,Height=32,FlatStyle=FlatStyle.Flat,ForeColor=primary?Ink:Paper,BackColor=primary?Gold:Surface,Cursor=Cursors.Hand,Margin=new Padding(0,0,10,0),UseMnemonic=false};
    private sealed record RecipeChoice(CompanionRecipe Recipe){public override string ToString()=>$"{Recipe.Name} · {Recipe.Profession} · #{Recipe.Id}";}
    protected override void Dispose(bool disposing)
    {
        if(disposing){_lifetime.Cancel();_searchTimer.Dispose();foreach(var image in _rowImages)image.Dispose();foreach(var image in _icons.Values)image.Dispose();_icons.Clear();}
        base.Dispose(disposing);
    }
}
