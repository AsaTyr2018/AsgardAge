using System.Text.Json;
using Asgard.Companion;

namespace AsgardLauncher;

internal static class CompanionDiagnostics
{
    public static void LanguageTest(string output)
    {
        using var root=new Panel();var heading=new Label{Text="Welcome, Asatyr"};
        var user=new TextBox{Text="Asatyr_Ä"};var password=new TextBox{Text="unchanged-text",UseSystemPasswordChar=true};
        var category=new ComboBox();category.Items.Add("Materials");category.SelectedIndex=0;
        var grid=new DataGridView();grid.Columns.Add("Category","Category");grid.Rows.Add("Materials");
        root.Controls.AddRange([heading,user,password,category,grid]);UiText.Attach(root);
        var selectionChanges=0;category.SelectedIndexChanged+=(_,_)=>selectionChanges++;
        for(var i=0;i<20;i++)
        {
            UiText.SetLanguage("de");
            if(category.GetItemText(category.SelectedItem)!="Materialien")throw new InvalidOperationException("German filter display is empty or untranslated");
            if(heading.Text!="Willkommen, Asatyr"||grid.Columns[0].HeaderText!="Kategorie")throw new InvalidOperationException("German interface not applied");
            if(user.Text!="Asatyr_Ä"||password.Text!="unchanged-text"||!Equals(category.SelectedItem,"Materials")||!Equals(grid.Rows[0].Cells[0].Value,"Materials"))throw new InvalidOperationException("Language modified editable data or protocol keys");
            UiText.SetLanguage("en");if(heading.Text!="Welcome, Asatyr"||grid.Columns[0].HeaderText!="Category")throw new InvalidOperationException("English interface not restored");
        }
        if(selectionChanges!=0)throw new InvalidOperationException("Language refresh changed the selected filter");
        var legacy=JsonSerializer.Deserialize<CompanionSettings>("{\"Username\":\"Player\",\"RememberPassword\":false,\"GamePath\":\"archeage.exe\"}")!;
        if(legacy.Language!="en"||legacy.GameLanguage!="en")throw new InvalidOperationException("Legacy settings language defaults failed");
        File.WriteAllText(output,JsonSerializer.Serialize(new{passed=true,languageSwitches=40,editableDataPreserved=true,protocolValuesPreserved=true,legacyDefaultsEnglish=true}));
    }
    public static void RouteCheck(string input,string output)
    {
        using var data=JsonDocument.Parse(File.ReadAllText(input));var atlas=JsonSerializer.Deserialize<CompanionAtlas>(data.RootElement.GetProperty("Atlas").GetRawText())!;
        var m=atlas.Maps.Single(x=>x.Key=="z9");var points=(atlas.Streets??[]).Where(s=>s.World==m.World).SelectMany(s=>s.Points).Where(p=>CompanionMapNavigation.Contains(m,p)).ToArray();
        var first=new CompanionPoint(m.X+m.Width*.3,m.Y+m.Height*.4);var last=new CompanionPoint(m.X+m.Width*.7,m.Y+m.Height*.6);
        var start=points.MinBy(p=>CompanionRoutePlanner.Distance(p,first))!;var end=points.MinBy(p=>CompanionRoutePlanner.Distance(p,last))!;
        var watch=System.Diagnostics.Stopwatch.StartNew();var route=CompanionRoutePlanner.Plan(m.World,start,end,atlas.Routes,true,atlas.Streets);watch.Stop();
        if(route.Legs.Length==0)throw new InvalidOperationException("Actual Mahadevi street route was not found");
        if(route.Legs.Any(l=>l.Mode.StartsWith("Zugang")&&l.Meters>500))throw new InvalidOperationException("Long offroad connector");
        File.WriteAllText(output,JsonSerializer.Serialize(new{route.Meters,route.Seconds,elapsedMs=watch.ElapsedMilliseconds,legs=route.Legs.Select(l=>new{l.Mode,l.Meters,l.Seconds,vertices=l.Points.Length}),route.Message},new JsonSerializerOptions{WriteIndented=true}));
    }
    public static async Task LiveTest(string output)
    {
        using var input = JsonDocument.Parse(await Console.In.ReadToEndAsync());
        var user = input.RootElement.GetProperty("username").GetString()!;
        var password = input.RootElement.GetProperty("password").GetString()!;
        using var api = new CompanionClient();
        var session = await api.Login(user, password);
        try
        {
            var overview = await api.Overview();var auctions = await api.Auctions(new());
            var unchanged = await api.Auctions(new());
            var items = await api.Items(new("Stone"));var launch = await api.Launch();
            var lumber=await api.Item(8337);
            var craftable=await api.Items(new("Lumber",Craftable:true));
            var hidden=await api.Items(new("attr_test"));
            using var lumberIcon=await api.Icon(lumber.Item.IconId);
            if(lumber.Item.Name!="Lumber" || lumber.Recipes.Length==0 || lumber.UsedIn.Length==0 ||
               !lumber.RelatedItems.Any(i=>i.Name=="Log") || lumberIcon is null || lumberIcon.Width<24 ||
               craftable.Entries.Any(i=>i.Internal||i.RecipeCount==0) || hidden.Total!=0)
                throw new InvalidOperationException("Item journal, reverse recipes, native icon or default filters failed");
            var deniedTrade = await api.Trade(new(Guid.NewGuid(), 0, 0, "buyout", 1, 1, 0, 1, 1));
            var atlas = await api.Atlas();var live = await api.MapLive();var project = await api.Project();
            UiText.SetLanguage("de");
            var germanProject=await api.Project();var germanLumber=await api.Item(8337);
            var germanAuctions=await api.Auctions(new());var germanUnchanged=await api.Auctions(new());
            if(germanProject.Tasks.Any(t=>new[]{t.Milestone,t.Title,t.Detail,t.Validation}.Any(s=>s.Contains("Ã")||s.Contains("Â"))) ||
                germanProject.Tasks.Length!=project.Tasks.Length || germanLumber.Item.Name==lumber.Item.Name ||
                germanLumber.Recipes.Length!=lumber.Recipes.Length || germanLumber.UsedIn.Length!=lumber.UsedIn.Length ||
                germanAuctions is null || germanUnchanged is not null)
                throw new InvalidOperationException("Bilingual project, catalog or language-specific ETag failed");
            UiText.SetLanguage("en");
            if((atlas.Streets?.Length??0)<100)throw new InvalidOperationException("Native street network missing");
            if (atlas.Maps.Length < 3 || !atlas.Maps.Any(m=>m.Key=="z49") || !atlas.Maps.Any(m=>m.Key=="s278"))
                throw new InvalidOperationException("Map catalog incomplete");
            using var mapImage = await api.MapImage("z9");
            if (mapImage.Width < 100 || project.Tasks.Length < 7) throw new InvalidOperationException("Map image or project plan missing");
            if (deniedTrade.Success) throw new InvalidOperationException("Invalid character was allowed to trade");
            if (launch.Token.Length != 87 || launch.Host == "127.0.0.1" || launch.Port != 1237 || launch.ServerId != 1)
                throw new InvalidOperationException("Invalid launch response");
            var report = new { authenticated = true, ownCharacters = overview.Characters.Length, characterLevels = overview.Characters.Select(c => new { c.Name, c.Level }),
                auctions = auctions!.Total, firstPage = auctions.Entries.Length, etagNotModified = unchanged is null,
                itemSearchMatches = items.Total, launchProof = "fresh one-use proof received; game not started", launch.Host,
                overview.Loyalty, overview.Credits, invalidCharacterTradeDenied = !deniedTrade.Success,
                journalName=lumber.Item.Name,craftingRecipes=lumber.Recipes.Length,usedIn=lumber.UsedIn.Length,
                nativeIconWidth=lumberIcon.Width,defaultTestItemsHidden=hidden.Total==0,
                maps=atlas.Maps.Length, routes=atlas.Routes.Length, streets=atlas.Streets?.Length??0,liveMarkers=live.Markers.Length,
                mapImageWidth=mapImage.Width, projectTasks=project.Tasks.Length, project.Version };
            File.WriteAllText(Path.ChangeExtension(output,"languages.json"),JsonSerializer.Serialize(new{germanItem=germanLumber.Item.Name,germanDescription=germanLumber.Description.Length,
                germanProjectTasks=germanProject.Tasks.Length,mojibakeAbsent=true,languageSpecificEtag=true,recipesPreserved=true}));
            var mapPreview = new { Atlas=atlas, Live=live };
            File.WriteAllText(Path.ChangeExtension(output,"atlas.json"),JsonSerializer.Serialize(mapPreview));
            File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally { await api.Logout(); }
        if (!await api.SessionDenied(session.Token)) throw new InvalidOperationException("Logout did not revoke session");
    }
    public static void SelfTest(string? output)
    {
        var name = "SelfTest_" + Guid.NewGuid().ToString("N");
        try
        {
            if (CredentialVault.Load(name) is not null) throw new InvalidOperationException("Unexpected test credential");
            CredentialVault.Save(name, "Companion-äöü-試験");
            if (CredentialVault.Load(name) != "Companion-äöü-試験") throw new InvalidOperationException("Credential roundtrip failed");
            CredentialVault.Forget(name);
            if (CredentialVault.Load(name) is not null) throw new InvalidOperationException("Credential removal failed");
            var settings = JsonSerializer.Serialize(new CompanionSettings("Test", true, "archeage.exe"));
            if (settings.Contains("Companion-ä")) throw new InvalidOperationException("Password in settings");
            var token = LauncherForm.CreateToken("Test", "password", new Challenge(new string('a',43), "abc1234567890123", 1000));
            if (token.Length != 87) throw new InvalidOperationException("Invalid proof length");
            if (output is not null) File.WriteAllText(output, "PASS: Windows credential Unicode roundtrip, removal, settings serialization and game proof format.");
        }
        finally { CredentialVault.Forget(name); }
    }
}
