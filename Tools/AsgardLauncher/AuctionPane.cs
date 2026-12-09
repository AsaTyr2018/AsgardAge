using Asgard.Companion;

namespace AsgardLauncher;

internal interface ICompanionAuctionClient
{
    Task<CompanionPage<CompanionAuction>?> Auctions(CompanionQuery query, bool force = false, CancellationToken ct = default);
    Task<CompanionOverview> Overview(CancellationToken ct = default);
    Task<CompanionTradeReceipt> Trade(CompanionTradeRequest request);
}

/// <summary>Independent, cancellable auction browsing. The grid paints only visible rows.</summary>
internal sealed class AuctionPane : UserControl
{
    private static readonly Color Ink=Color.FromArgb(12,27,34), Panel=Color.FromArgb(21,45,52),
        Gold=Color.FromArgb(222,191,131), Muted=Color.FromArgb(151,178,181);
    private readonly ICompanionAuctionClient _api;
    private readonly Action<Exception> _error;
    private readonly CancellationTokenSource _lifetime=new();
    private CancellationTokenSource? _request;
    private readonly TextBox _search=new(){PlaceholderText="Name or item ID …",Dock=DockStyle.Fill};
    private readonly ComboBox _category=Combo(["All categories","Weapons","Armor","Accessories","Ships & vehicles","Mounts & pets","Housing & decor","Materials","Designs","Other"]),
        _seller=Combo(["All sellers","Player listings","Bot listings"]), _sort=Combo(["Newest listings","Unit price","Ending soon","Name"]);
    private readonly SmoothGrid _grid=new();
    private readonly Label _state=new(){AutoSize=true,ForeColor=Muted,Text="Loading …"},
        _pagination=new(){Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Muted},
        _selection=new(){Dock=DockStyle.Fill,AutoEllipsis=true,ForeColor=Gold,Text="Select a listing to review its price and trade."};
    private readonly Button _previous=Button("‹ Previous"),_next=Button("Next ›"),_bid=Button("Place bid"),_buy=Button("Buy now",true);
    private readonly ComboBox _character=new(){DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
    private readonly System.Windows.Forms.Timer _debounce=new(){Interval=300};
    private CompanionAuction[] _rows=[];
    private CompanionOverview? _overview;
    private DateTime _overviewAt=DateTime.MinValue;
    private Task? _refreshTask;
    private bool _pending,_force=true,_trading,_preview,_hasSnapshot;
    private int _revision,_page=1,_total;
    private sealed record CharacterChoice(uint Id,string Name){public override string ToString()=>Name;}

    internal AuctionPane(ICompanionAuctionClient api,Action<Exception> error,bool preview=false)
    {
        _api=api;_error=error;_preview=preview;Dock=DockStyle.Fill;BackColor=Ink;
        var layout=new SmoothTable{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Margin=Padding.Empty};
        layout.ColumnStyles.Add(new(SizeType.Percent,100));
        foreach(var h in new[]{44,40})layout.RowStyles.Add(new(SizeType.Absolute,h));
        layout.RowStyles.Add(new(SizeType.Percent,100));layout.RowStyles.Add(new(SizeType.Absolute,42));layout.RowStyles.Add(new(SizeType.Absolute,76));
        var heading=new SmoothTable{Dock=DockStyle.Fill,ColumnCount=2,Margin=Padding.Empty};
        heading.ColumnStyles.Add(new(SizeType.Percent,60));heading.ColumnStyles.Add(new(SizeType.Percent,40));
        heading.Controls.Add(new Label{Text="Auction house",Font=new Font("Georgia",18),ForeColor=Gold,AutoSize=true},0,0);
        _state.Anchor=AnchorStyles.Right|AnchorStyles.Top;heading.Controls.Add(_state,1,0);layout.Controls.Add(heading,0,0);
        var filters=new SmoothTable{Dock=DockStyle.Fill,ColumnCount=5,Margin=Padding.Empty};
        filters.ColumnStyles.Add(new(SizeType.Percent,100));foreach(var w in new[]{165,135,135,112})filters.ColumnStyles.Add(new(SizeType.Absolute,w));
        foreach(var c in new Control[]{_search,_category,_seller,_sort}){c.Margin=new Padding(0,0,8,6);filters.Controls.Add(c);}
        var refresh=Button("Refresh");refresh.Dock=DockStyle.Fill;refresh.Margin=new Padding(0,0,0,6);refresh.Click+=async(_,_)=>await RefreshLive(true);filters.Controls.Add(refresh);layout.Controls.Add(filters,0,1);
        ConfigureGrid();layout.Controls.Add(_grid,0,2);
        var pager=new SmoothTable{Dock=DockStyle.Fill,ColumnCount=3,Margin=Padding.Empty};
        pager.ColumnStyles.Add(new(SizeType.Absolute,100));pager.ColumnStyles.Add(new(SizeType.Percent,100));pager.ColumnStyles.Add(new(SizeType.Absolute,100));
        _previous.Dock=_next.Dock=DockStyle.Fill;pager.Controls.Add(_previous,0,0);_pagination.Padding=new Padding(12,0,0,0);pager.Controls.Add(_pagination,1,0);pager.Controls.Add(_next,2,0);layout.Controls.Add(pager,0,3);
        var trade=new SmoothTable{Dock=DockStyle.Fill,ColumnCount=3,RowCount=2,BackColor=Panel,Padding=new Padding(10,6,10,6),Margin=Padding.Empty};
        trade.RowStyles.Add(new(SizeType.Absolute,24));trade.RowStyles.Add(new(SizeType.Percent,100));
        trade.ColumnStyles.Add(new(SizeType.Percent,100));trade.ColumnStyles.Add(new(SizeType.Absolute,120));trade.ColumnStyles.Add(new(SizeType.Absolute,120));
        trade.Controls.Add(_selection,0,0);trade.SetColumnSpan(_selection,3);trade.Controls.Add(_character,0,1);
        _bid.Dock=_buy.Dock=DockStyle.Fill;trade.Controls.Add(_bid,1,1);trade.Controls.Add(_buy,2,1);layout.Controls.Add(trade,0,4);Controls.Add(layout);
        _debounce.Tick+=async(_,_)=>{_debounce.Stop();await RefreshLive(true);};
        _search.TextChanged+=(_,_)=>{Changed();_debounce.Stop();_debounce.Start();};
        _search.KeyDown+=async(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;_debounce.Stop();await RefreshLive(true);}};
        foreach(var combo in new[]{_category,_seller,_sort})combo.SelectedIndexChanged+=async(_,_)=>{Changed();await RefreshLive(true);};
        _previous.Click+=async(_,_)=>{if(_page>1){_page--;Changed(false);await RefreshLive(true);}};
        _next.Click+=async(_,_)=>{if(_page*100<_total){_page++;Changed(false);await RefreshLive(true);}};
        _grid.SelectionChanged+=(_,_)=>UpdateSelection();_character.SelectedIndexChanged+=(_,_)=>UpdateSelection();
        _bid.Click+=async(_,_)=>await Trade(false);_buy.Click+=async(_,_)=>await Trade(true);UpdateSelection();
    }
    private static ComboBox Combo(string[] values)
    {var c=new ComboBox{Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList,DropDownWidth=230};c.Items.AddRange(values);c.SelectedIndex=0;return c;}
    private static Button Button(string text,bool primary=false)=>new(){Text=text,FlatStyle=FlatStyle.Flat,UseMnemonic=false,BackColor=primary?Gold:Panel,ForeColor=primary?Ink:Color.White,Cursor=Cursors.Hand,Margin=new Padding(4,4,0,4)};
    private void ConfigureGrid()
    {
        _grid.Dock=DockStyle.Fill;_grid.BackgroundColor=Ink;_grid.BorderStyle=BorderStyle.None;_grid.ReadOnly=true;_grid.VirtualMode=true;
        _grid.AllowUserToAddRows=_grid.AllowUserToDeleteRows=_grid.AllowUserToResizeRows=false;_grid.RowHeadersVisible=false;_grid.MultiSelect=false;
        _grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;_grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
        _grid.EnableHeadersVisualStyles=false;_grid.GridColor=Panel;_grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
        _grid.ColumnHeadersHeight=36;_grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;_grid.RowTemplate.Height=46;
        _grid.DefaultCellStyle=new(){BackColor=Ink,ForeColor=Color.White,SelectionBackColor=Color.FromArgb(44,75,79),SelectionForeColor=Color.White,Padding=new Padding(8,0,4,0)};
        _grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(15,33,40);_grid.ColumnHeadersDefaultCellStyle=new(){BackColor=Panel,ForeColor=Gold,Font=new Font("Segoe UI",9,FontStyle.Bold)};
        foreach(var (name,weight) in new[]{("Item",260f),("Qty",70f),("Unit price",95f),("Buyout",100f),("Bid",90f),("Seller",115f),("Time left",80f)})
        {var i=_grid.Columns.Add(name,name);_grid.Columns[i].FillWeight=weight;_grid.Columns[i].SortMode=DataGridViewColumnSortMode.NotSortable;}
        _grid.CellValueNeeded+=(_,e)=>{if(e.RowIndex>=_rows.Length)return;var a=_rows[e.RowIndex];e.Value=e.ColumnIndex switch{
            0=>a.Name+"\n"+UiText.T(a.Category)+" · "+UiText.F($"Grade {a.Grade}"),1=>a.Quantity,2=>a.Quantity>0&&a.BuyoutPrice>0?CompactMoney(a.BuyoutPrice/a.Quantity):"—",
            3=>CompactMoney(a.BuyoutPrice),4=>CompactMoney(Math.Max(a.BidPrice,a.StartPrice)),5=>a.IsBot?UiText.T("Market bot"):a.Seller,6=>Remaining(a.EndsAt),_=>""};};
        _grid.CellToolTipTextNeeded+=(_,e)=>{if(e.RowIndex>=0&&e.RowIndex<_rows.Length){var a=_rows[e.RowIndex];e.ToolTipText=$"{a.Name}\n{UiText.T(a.Category)} · {UiText.F($"Grade {a.Grade}")} · Lv {a.Level}\nItem {a.ItemId} · Listing {a.Id}";}};
        _grid.Columns[0].DefaultCellStyle.WrapMode=DataGridViewTriState.True;
    }
    private void Changed(bool resetPage=true){if(resetPage)_page=1;_revision++;_force=true;_hasSnapshot=false;_request?.Cancel();}
    private CompanionQuery Query()=>new(_search.Text.Trim(),_page,100,_seller.SelectedIndex switch{1=>"players",2=>"bots",_=>"all"},
        _sort.SelectedIndex switch{1=>"price",2=>"ending",3=>"name",_=>"newest"},_category.SelectedIndex>0?_category.SelectedItem!.ToString()!:"all");
    public Task RefreshLive(bool force=false)
    {
        if(_preview||IsDisposed)return Task.CompletedTask;
        _force|=force;_pending=true;
        if(_refreshTask is {IsCompleted:false})return _refreshTask;
        return _refreshTask=RefreshLoop();
    }
    private async Task RefreshLoop()
    {
        do
        {
            _pending=false;var revision=_revision;var force=_force||!_hasSnapshot;_force=false;
            using var request=CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);_request=request;
            try
            {
                // Every new view/filter asks for a full snapshot. Conditional polls are safe
                // only after this particular grid has received its first page.
                var result=await _api.Auctions(Query(),force,request.Token);
                if(IsDisposed||revision!=_revision)continue;
                if(result is not null)Display(result);else _grid.InvalidateColumn(6);
                _state.Text=UiText.F($"Live · {DateTime.Now:HH:mm:ss}");
                if(DateTime.UtcNow-_overviewAt>TimeSpan.FromSeconds(30))
                {var overview=await _api.Overview(request.Token);if(IsDisposed||revision!=_revision)continue;SetOverview(overview);}
            }
            catch(OperationCanceledException) when(request.IsCancellationRequested){ }
            catch(Exception ex) when(ex is HttpRequestException or UnauthorizedAccessException or InvalidOperationException or OperationCanceledException)
            {if(!IsDisposed){_state.Text=UiText.T("Refresh failed · retry available");_error(ex);}}
            finally{if(ReferenceEquals(_request,request))_request=null;}
        }while(_pending&&!IsDisposed&&!_lifetime.IsCancellationRequested);
    }
    internal void Display(CompanionPage<CompanionAuction> page)
    {
        var selected=Selected()?.Id;var scroll=_grid.FirstDisplayedScrollingRowIndex;
        var sameOrder=_rows.Select(r=>r.Id).SequenceEqual(page.Entries.Select(r=>r.Id));
        _rows=page.Entries;_page=page.Page;_total=page.Total;
        _hasSnapshot=true;
        if(!sameOrder)
        {
            _grid.BeginUpdate();
            try
            {
                _grid.RowCount=_rows.Length;var index=Array.FindIndex(_rows,r=>r.Id==selected);
                _grid.ClearSelection();_grid.CurrentCell=null;
                if(index>=0)_grid.CurrentCell=_grid.Rows[index].Cells[0];
                if(scroll>=0&&scroll<_rows.Length)_grid.FirstDisplayedScrollingRowIndex=scroll;
            }
            finally{_grid.EndUpdate();}
        }
        _grid.Invalidate();_pagination.Text=UiText.F($"{_total:N0} listings · Page {_page} / {Math.Max(1,(_total+99)/100)}");
        _previous.Enabled=_page>1;_next.Enabled=_page*100<_total;UpdateSelection();
    }
    private void SetOverview(CompanionOverview value)
    {
        _overview=value;_overviewAt=DateTime.UtcNow;var selected=(_character.SelectedItem as CharacterChoice)?.Id;
        var choices=value.Characters.Select(c=>new CharacterChoice(c.Id,c.Name+(c.Online?" · online":" · offline"))).ToArray();
        if(!_character.Items.Cast<CharacterChoice>().SequenceEqual(choices))
        {_character.Items.Clear();_character.Items.AddRange(choices);if(choices.Length>0)_character.SelectedIndex=Math.Max(0,Array.FindIndex(choices,c=>c.Id==selected));}
        UpdateSelection();
    }
    private CompanionAuction? Selected()=>_grid.CurrentCell is {} cell&&cell.RowIndex<_rows.Length?_rows[cell.RowIndex]:null;
    private void UpdateSelection()
    {
        var lot=Selected();var id=(_character.SelectedItem as CharacterChoice)?.Id;var online=_overview?.Characters.Any(c=>c.Id==id&&c.Online)==true;
        _selection.Text=lot is null?UiText.T("Select a listing to review its price and trade."):$"{lot.Quantity} × {lot.Name}  ·  {UiText.T("Buyout")}: {LauncherForm.Money(lot.BuyoutPrice)}";
        _bid.Enabled=!_trading&&lot is not null&&online;_buy.Enabled=_bid.Enabled&&lot!.BuyoutPrice>0;
    }
    private async Task Trade(bool buy)
    {
        if(_preview||_trading||Selected() is not {} lot||_character.SelectedItem is not CharacterChoice character)return;
        var amount=lot.BuyoutPrice;
        if(!buy)
        {
            using var dialog=new Form{Text=UiText.T("Place bid"),ClientSize=new Size(460,220),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Ink,ForeColor=Color.White};
            var value=new NumericUpDown{Location=new Point(20,80),Width=300,DecimalPlaces=4,Increment=.0001m,Minimum=.0001m,Maximum=100000000m,Value=Math.Min(100000000m,Math.Max(1L,Math.Max(lot.StartPrice,lot.BidPrice+1))/10000m)};
            dialog.Controls.Add(new Label{Text=lot.Name+"\n"+UiText.T("Bid in gold (4 decimal places = copper)"),Location=new Point(20,20),Size=new Size(420,50)});dialog.Controls.Add(value);
            var ok=Button("Review bid",true);ok.SetBounds(20,145,150,36);ok.DialogResult=DialogResult.OK;var cancel=Button("Cancel");cancel.SetBounds(185,145,130,36);cancel.DialogResult=DialogResult.Cancel;
            dialog.Controls.AddRange([ok,cancel]);dialog.AcceptButton=ok;dialog.CancelButton=cancel;UiText.Attach(dialog);
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;amount=decimal.ToInt64(value.Value*10000m);
            if(lot.BuyoutPrice>0&&amount>=lot.BuyoutPrice){_error(new InvalidOperationException("This bid reaches the buyout price. Use Buy now explicitly."));return;}
        }
        if(MessageBox.Show(this,UiText.T($"{lot.Quantity} × {lot.Name}\nCharacter: {character.Name}\n{(buy?"Buyout":"Bid")}: {LauncherForm.Money(amount)}\n\nConfirm this transaction?"),UiText.T(buy?"Buyout confirmation":"Bid confirmation"),MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        _trading=true;UpdateSelection();
        try
        {
            var receipt=await _api.Trade(new(Guid.NewGuid(),character.Id,lot.Id,buy?"buyout":"bid",amount,lot.BuyoutPrice,lot.BidPrice,lot.Quantity,lot.ItemInstanceId));
            if(IsDisposed)return;_overviewAt=DateTime.MinValue;await RefreshLive(true);if(!IsDisposed)MessageBox.Show(this,UiText.T(receipt.Message)+(receipt.Success?UiText.F($"\nCharged: {LauncherForm.Money(receipt.Charged)}"):""),UiText.T("Asgard Auction house"));
        }
        catch(Exception ex) when(ex is HttpRequestException or OperationCanceledException)
        {if(!IsDisposed)_error(new InvalidOperationException("Response uncertain. Check the listing, gold and game mail before trading again."));}
        catch(Exception ex) when(ex is UnauthorizedAccessException or InvalidOperationException)
        {if(!IsDisposed)_error(ex);}
        finally{_trading=false;if(!IsDisposed)UpdateSelection();}
    }
    private static string Remaining(DateTimeOffset end){var t=end-DateTimeOffset.UtcNow;return t.TotalSeconds<=0?UiText.T("Expired"):t.TotalDays>=1?$"{(int)t.TotalDays}d {t.Hours}h":t.TotalHours>=1?$"{(int)t.TotalHours}h {t.Minutes}m":$"{Math.Max(1,t.Minutes)}m";}
    private static string CompactMoney(long copper)
    {if(copper<=0)return "—";var parts=new List<string>();if(copper>=10000)parts.Add($"{copper/10000:N0}g");if(copper/100%100>0)parts.Add($"{copper/100%100}s");if(copper%100>0)parts.Add($"{copper%100}c");return string.Join(" ",parts);}
    internal void ReloadLanguage(){Changed(false);_overviewAt=DateTime.MinValue;_ = RefreshLive(true);}
    internal void SetPreview(CompanionPage<CompanionAuction> page,CompanionOverview overview){Display(page);SetOverview(overview);_state.Text=UiText.T("Live listings");}
    protected override void Dispose(bool disposing){if(disposing){_lifetime.Cancel();_request?.Cancel();_debounce.Dispose();_lifetime.Dispose();}base.Dispose(disposing);}
}
