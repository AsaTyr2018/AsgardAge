using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Asgard.Companion;

namespace AsgardLauncher;

internal static class WorkspaceDiagnostics
{
    private static T Field<T>(object instance,string name)=>(T)instance.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(instance)!;
    private static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    private sealed class AuctionSource : ICompanionAuctionClient
    {
        public readonly List<(string Search,bool Force)> Calls=[];
        public TaskCompletionSource<CompanionPage<CompanionAuction>?>? Delayed;
        public bool FailNext;
        public CancellationToken LastToken;
        public Task<CompanionPage<CompanionAuction>?> Auctions(CompanionQuery q,bool force=false,CancellationToken ct=default)
        {
            Calls.Add((q.Search,force));
            LastToken=ct;
            if(FailNext){FailNext=false;throw new HttpRequestException("Diagnostic transient failure");}
            if(Delayed is {} delayed){Delayed=null;return delayed.Task;}
            return Task.FromResult<CompanionPage<CompanionAuction>?>(force?Page(q.Search):null);
        }
        public Task<CompanionOverview> Overview(CancellationToken ct=default)=>Task.FromResult(Account());
        public Task<CompanionTradeReceipt> Trade(CompanionTradeRequest request)=>throw new InvalidOperationException("UI diagnostics must never trade");
    }
    private static CompanionOverview Account()=>new("Preview",1,3,133,2000,1000,0,500,0,[new(1,"Player",55,"Firran","Gunslinger",100000,0,true,196)]);
    private static CompanionPage<CompanionAuction> Page(string search="")=>new(Enumerable.Range(1,100).Select(i=>new CompanionAuction((ulong)i,(uint)i,(search.Length>0?search:"Lumber")+" "+i,4,15,"Materials",100,100,0,1000,"Market",true,DateTimeOffset.UtcNow,DateTimeOffset.UtcNow.AddHours(1),(ulong)(1000+i))).ToArray(),2000,1,100,DateTimeOffset.UtcNow);

    public static void Run(string output)
    {
        using var host=new Form{StartPosition=FormStartPosition.Manual,Location=new Point(-20000,-20000),ClientSize=new Size(1100,700),ShowInTaskbar=false};
        host.Shown+=async(_,_)=>
        {
            try
            {
                var source=new AuctionSource();var errors=new List<Exception>();long updateMs=0;
                using(var first=new AuctionPane(source,errors.Add))
                {
                    host.Controls.Add(first);await first.RefreshLive();
                    Require(Field<CompanionAuction[]>(first,"_rows").Length==100,"First opening is empty");
                    foreach(var name in new[]{"_category","_seller","_sort","_character"})
                    {var combo=Field<ComboBox>(first,name);Require(!string.IsNullOrWhiteSpace(combo.GetItemText(combo.SelectedItem)),"Empty filter/character selection");}
                    var grid=Field<SmoothGrid>(first,"_grid");Require(grid.VirtualMode,"Auction grid must be virtual");
                    grid.CurrentCell=grid.Rows[8].Cells[0];await first.RefreshLive();
                    Require(grid.CurrentCell?.RowIndex==8&&grid.RowCount==100,"304 polling lost rows or selection");
                    host.Controls.Remove(first);
                }
                using(var second=new AuctionPane(source,errors.Add))
                {
                    host.Controls.Add(second);await second.RefreshLive();
                    Require(source.Calls.Count(c=>c.Force)==2&&Field<CompanionAuction[]>(second,"_rows").Length==100,"Reopening reused an ETag without a grid snapshot");
                    var delayed=new TaskCompletionSource<CompanionPage<CompanionAuction>?>(TaskCreationOptions.RunContinuationsAsynchronously);source.Delayed=delayed;
                    var old=second.RefreshLive(true);Field<TextBox>(second,"_search").Text="Iron";var latest=second.RefreshLive(true);
                    delayed.SetResult(Page("obsolete"));await latest;await old;
                    Require(Field<CompanionAuction[]>(second,"_rows").All(r=>r.Name.StartsWith("Iron")),"Late response replaced the latest filter");
                    var grid=Field<SmoothGrid>(second,"_grid");grid.CurrentCell=grid.Rows[9].Cells[0];
                    var watch=Stopwatch.StartNew();for(var i=0;i<30;i++)second.Display(Page("Iron"));watch.Stop();
                    updateMs=watch.ElapsedMilliseconds;
                    Require(grid.CurrentCell?.RowIndex==9,"Snapshot replacement lost lot selection");
                    Require(watch.ElapsedMilliseconds<2500,"Auction page replacement blocks the UI");
                    foreach(var language in new[]{"de","en"}){UiText.SetLanguage(language);UiText.Attach(second);second.PerformLayout();Require(!grid.Bounds.IsEmpty,"Auction layout collapsed");}
                    host.Controls.Remove(second);
                }
                Require(errors.Count==0,"Auction refresh emitted an error");
                using(var recovering=new AuctionPane(source,errors.Add))
                {
                    source.FailNext=true;await recovering.RefreshLive();await recovering.RefreshLive();
                    Require(Field<CompanionAuction[]>(recovering,"_rows").Length==100&&source.Calls[^1].Force,"Failed first load left subsequent polls stuck on 304");
                }
                Require(errors.Count==1,"Transient failure was not reported exactly once");
                var leaving=new AuctionPane(source,errors.Add);
                source.Delayed=new(TaskCreationOptions.RunContinuationsAsynchronously);var completion=source.Delayed;
                var pending=leaving.RefreshLive();leaving.Dispose();Require(source.LastToken.IsCancellationRequested,"Leaving did not cancel its request");
                completion.SetResult(Page());await pending;
                Require(errors.Count==1,"Disposed view tried to apply a late response");
                // Neighboring return paths used to erase an earlier path's colored
                // center with their dark casing. Both input orders must stay legible.
                using(var overlay=new MapCanvas{Size=new Size(1000,600),Map=new("test","Test","main_world","",0,0,1000,600,1000,600),ShowRoutes=true})
                using(var background=new Bitmap(1000,600))
                using(var frame=new Bitmap(1000,600))
                {
                    overlay.Texture=background;
                    var outbound=new CompanionRoute(1,"Out","Luftschiff","main_world",10,[[new(100,300),new(900,300)]],[]);
                    var inbound=outbound with{Id=2,Segments=[[new(900,302),new(100,302)]]};
                    foreach(var order in new[]{new[]{outbound,inbound},new[]{inbound,outbound}})
                    {
                        overlay.Routes=order;overlay.DrawToBitmap(frame,overlay.ClientRectangle);
                        for(var x=140;x<860;x++)
                        {var c=frame.GetPixel(x,300);Require(c.B>220&&c.G>150&&c.R<100,"Return-path casing erased a transport route");}
                    }
                    overlay.ShowRoutes=false;overlay.ResourceTypes=new(){[1]=new(1,"Flower","Plants")};
                    overlay.Resources=[new(1,1,"main_world",300,300,0),new(2,1,"main_world",700,300,0,"garden_world",378)];
                    overlay.DrawToBitmap(frame,overlay.ClientRectangle);
                    var hits=Field<List<(RectangleF Bounds,CompanionResourceNode Node,int Count)>>(overlay,"_resourceHits");
                    Require(hits.Count==1&&hits[0].Node.Id==1,"Garden resource leaked onto Erenor");
                    overlay.Map=overlay.Map with{World="garden_world"};overlay.DrawToBitmap(frame,overlay.ClientRectangle);
                    Require(hits.Count==1&&hits[0].Node.Id==2&&hits[0].Node.World=="main_world","Garden resource missing or physical world changed");
                }
                var atlas=new CompanionAtlas([new("w2","Erenor","main_world","",0,0,4096,4096,928,556),new("z9","Mahadevi","main_world","w2",0,0,4096,4096,928,556)],[],[new(1,"main_world",[new(1200,1600),new(2800,2400)])]);
                using var texture=new Bitmap(928,556);
                var mapSizes=new List<object>();
                using(var pane=new MapPane(null!))
                {
                    host.Controls.Add(pane);pane.Preview(atlas,texture);UiText.Attach(pane);
                    foreach(var size in new[]{new Size(800,550),new Size(1100,700),new Size(1500,900)})
                    {
                        host.ClientSize=size;host.PerformLayout();pane.PerformLayout();Application.DoEvents();
                        var canvas=Field<MapCanvas>(pane,"_map");var split=Field<SplitContainer>(pane,"_workspace");
                        Require(split.Panel2Collapsed,"Empty route panel consumes map space");
                        Require(canvas.Width>=size.Width-12&&canvas.Height>=size.Height-(int)Math.Ceiling(105*pane.DeviceDpi/96d),"Map fails to use available workspace");
                        mapSizes.Add(new{width=size.Width,height=size.Height,mapWidth=canvas.Width,mapHeight=canvas.Height});
                    }
                    var workspace=Field<SplitContainer>(pane,"_workspace");
                    Field<ToolStripButton>(pane,"_planner").PerformClick();Require(!workspace.Panel2Collapsed,"Route drawer does not open");
                    Field<ToolStripButton>(pane,"_planner").PerformClick();Require(workspace.Panel2Collapsed,"Route drawer does not close");
                    pane.PreviewResources(new([new(1,"Oak Tree","Trees"),new(2,"Iron Vein","Mining"),new(3,"Haradium","Mining","Special"),new(4,"Quest herb","Plants","Quest")],
                        [new(1,1,"main_world",100,100,10),new(2,2,"main_world",200,200,10),new(3,3,"main_world",300,300,10),new(4,4,"main_world",400,400,10)],DateTimeOffset.UtcNow,"diagnostic"));
                    var resourceCanvas=Field<MapCanvas>(pane,"_map");Require(resourceCanvas.Resources.Length==4,"Resource layer missing");
                    Field<ComboBox>(pane,"_resourceCategory").SelectedIndex=2;
                    Require(resourceCanvas.Resources.Length==2,"Resource category filter failed");
                    Field<ComboBox>(pane,"_resourceKind").SelectedIndex=2;
                    Require(resourceCanvas.Resources.Length==1&&resourceCanvas.Resources[0].TemplateId==3,"Special mining filter failed");
                    Field<ComboBox>(pane,"_resourceKind").SelectedIndex=3;
                    Require(resourceCanvas.Resources.Length==0,"Quest and mining filters were not intersected");
                    Field<ComboBox>(pane,"_resourceCategory").SelectedIndex=0;
                    Require(resourceCanvas.Resources.Length==1&&resourceCanvas.Resources[0].TemplateId==4,"Quest gathering filter failed");
                    resourceCanvas.Resources=[];resourceCanvas.ResetView();
                    var picks=0;resourceCanvas.PointPicked+=_=>picks++;
                    void Mouse(string method,MouseButtons button,int x,int y)=>typeof(MapCanvas).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(resourceCanvas,[new MouseEventArgs(button,1,x,y,0)]);
                    Mouse("OnMouseDown",MouseButtons.Left,500,250);Mouse("OnMouseMove",MouseButtons.Left,560,290);
                    Mouse("OnMouseUp",MouseButtons.Left,560,290);Mouse("OnMouseClick",MouseButtons.Left,560,290);
                    Require(Field<PointF>(resourceCanvas,"_pan")!=PointF.Empty,"Left mouse drag did not pan");
                    Require(picks==0&&!Field<System.Windows.Forms.Timer>(resourceCanvas,"_singleClick").Enabled,"Drag also selected a map point");
                    Mouse("OnMouseDown",MouseButtons.Left,500,250);Mouse("OnMouseUp",MouseButtons.Left,500,250);Mouse("OnMouseClick",MouseButtons.Left,500,250);
                    var clickTimer=Field<System.Windows.Forms.Timer>(resourceCanvas,"_singleClick");Require(clickTimer.Enabled,"Short click was swallowed after dragging");
                    typeof(System.Windows.Forms.Timer).GetMethod("OnTick",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(clickTimer,[EventArgs.Empty]);
                    Require(picks==1,"Short click no longer selected a map point");
                    var leftPan=Field<PointF>(resourceCanvas,"_pan");
                    Mouse("OnMouseDown",MouseButtons.Right,500,250);Mouse("OnMouseMove",MouseButtons.Right,530,270);Mouse("OnMouseUp",MouseButtons.Right,530,270);
                    Require(Field<PointF>(resourceCanvas,"_pan")!=leftPan&&picks==1,"Right-drag compatibility failed");
                }
                using(var characters=new CharactersPane(null!,errors.Add,_=>{},"Preview",true))
                {
                    host.Controls.Add(characters);characters.Display(Account().Characters);
                    var content=Field<SmoothPanel>(characters,"_content");
                    Require(content.Controls[0] is FlowLayoutPanel roster&&roster.Controls.Count==1,"Roster must contain clickable cards");
                    var detail=new CompanionCharacterDetail(Account().Characters[0],"Female",1000,25,30,[new("Health",2500,"live")],[],DateTimeOffset.UtcNow);
                    characters.PreviewDetail(detail);var sheet=Field<object>(characters,"_sheet");
                    characters.PreviewDetail(detail with{Stats=[new("Health",2400,"live")]});
                    Require(ReferenceEquals(sheet,Field<object>(characters,"_sheet")),"Polling recreated the character sheet");
                    UiText.SetLanguage("de");characters.ReloadLanguage();UiText.SetLanguage("en");characters.ReloadLanguage();
                }
                File.WriteAllText(output,JsonSerializer.Serialize(new{passed=true,firstOpen=true,conditionalPollPreservesRowsAndSelection=true,reopenForcesSnapshot=true,firstLoadFailureRecovers=true,lateFilterResponseRejected=true,disposedViewCancelled=true,virtualRows=100,snapshotUpdates30Ms=updateMs,tradeCalls=0,routeDrawerToggle=true,resourceFilters=true,returnPathColorPreserved=true,gardenResourcesIsolated=true,physicalResourceWorldPreserved=true,leftDragPansWithoutClick=true,shortClickAfterDrag=true,characterCards=true,characterSheetPreservedOnPoll=true,mapSizes},new JsonSerializerOptions{WriteIndented=true}));
            }
            catch(Exception ex){File.WriteAllText(output,JsonSerializer.Serialize(new{passed=false,error=ex.ToString()}));Environment.ExitCode=1;}
            finally{host.Close();}
        };
        Application.Run(host);
    }

    public static async Task BrowseLive(string output)
    {
        using var input=JsonDocument.Parse(await Console.In.ReadToEndAsync());
        using var api=new CompanionClient();var session=await api.Login(input.RootElement.GetProperty("username").GetString()!,input.RootElement.GetProperty("password").GetString()!);
        try
        {
            var watch=Stopwatch.StartNew();var page=await api.Auctions(new(),true);var firstMs=watch.ElapsedMilliseconds;
            Require(page?.Entries.Length>0,"Live auction page is empty");Require(await api.Auctions(new()) is null,"Conditional auction poll did not return 304");
            watch.Restart();var reopened=await api.Auctions(new(),true);var reopenMs=watch.ElapsedMilliseconds;
            Require(reopened?.Entries.Length>0,"Forced reopened snapshot is empty");
            var filtered=await api.Auctions(new("Stone"),true);Require(filtered is not null,"Filtered snapshot missing");
            var atlas=await api.Atlas();var live=await api.MapLive();var directory=Path.GetDirectoryName(Path.GetFullPath(output))!;
            var resources=await api.Resources();
            Require(resources.Nodes.Length>0&&resources.Types.Length>0,"Resource catalog is empty");
            var resourceTypes=resources.Types.Select(t=>t.Id).ToHashSet();
            Require(resources.Nodes.All(n=>resourceTypes.Contains(n.TemplateId)&&double.IsFinite(n.X)&&double.IsFinite(n.Y)),"Invalid resource location");
            var overview=await api.Overview();var characterCount=0;var gearCount=0;
            foreach(var owned in overview.Characters.Take(3))
            {
                var character=await api.Character(owned.Id);Require(character.Character.Id==owned.Id,"Character ID mismatch");
                Require(character.Character.Online||character.Stats.All(s=>s.Source=="saved"),"Offline attributes incorrectly presented as live");
                File.WriteAllText(Path.Combine(directory,"character-"+owned.Id+".json"),JsonSerializer.Serialize(character));
                var icons=Path.Combine(directory,"Icons");Directory.CreateDirectory(icons);
                foreach(var iconId in character.Equipment.Select(e=>e.IconId).Where(i=>i>0).Distinct())
                {using var icon=await api.Icon(iconId);icon?.Save(Path.Combine(icons,iconId+".png"));}
                characterCount++;gearCount+=character.Equipment.Length;
            }
            foreach(var key in new[]{"w2","z9"}){using var image=await api.MapImage(key);image.Save(Path.Combine(directory,key+".png"));}
            File.WriteAllText(Path.ChangeExtension(output,"atlas.json"),JsonSerializer.Serialize(new{Atlas=atlas,Live=live,Resources=resources}));
            File.WriteAllText(output,JsonSerializer.Serialize(new{passed=true,total=page!.Total,rows=page.Entries.Length,firstRequestMs=firstMs,reopenRequestMs=reopenMs,conditional304=true,reopenedRows=reopened!.Entries.Length,filteredTotal=filtered!.Total,maps=atlas.Maps.Length,resourceLocations=resources.Nodes.Length,resourceTypes=resources.Types.Length,ownedCharacters=characterCount,equippedItems=gearCount,tradeCalls=0},new JsonSerializerOptions{WriteIndented=true}));
        }
        finally{await api.Logout();}
        Require(await api.SessionDenied(session.Token),"Diagnostic logout failed");
    }
}
