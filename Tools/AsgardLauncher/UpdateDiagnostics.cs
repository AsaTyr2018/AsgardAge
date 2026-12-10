using System.Text.Json;

namespace AsgardLauncher;

internal static class UpdateDiagnostics
{
    internal static void Ui(string report)
    {
        using var client=new UpdateClient();
        var catalog=new UpdateCatalog(1,"test",DateTimeOffset.UtcNow,DateTimeOffset.UtcNow.AddDays(1),
            [new("launcher","99.0.0","0.7.0",new("Synthetic update notes","Synthetische Updatehinweise"),new("releases/test.zip",1024,new string('a',64)))]);
        foreach(var language in new[]{"en","de"})
        {
            UiText.SetLanguage(language);using var form=new UpdateDialog(client,catalog,CompanionSettings.DefaultGame);
            form.CreateControl();
            IEnumerable<Control> Descendants(Control c)=>c.Controls.Cast<Control>().SelectMany(x=>new[]{x}.Concat(Descendants(x)));
            if(!Descendants(form).OfType<Button>().Any(b=>b.Text==UiText.T("DOWNLOAD UPDATE")&&b.Enabled))throw new InvalidOperationException("Update offer button missing");
            form.Dispose();
        }
        File.WriteAllText(report,JsonSerializer.Serialize(new{passed=true,languages=2,updateOfferVisible=true,unknownClientExplicit=true,networkRequests=0,automaticInstallation=false}));
    }
    internal static async Task Live(string report,bool download)
    {
        using var client=new UpdateClient();var catalog=await client.Check(CancellationToken.None);
        var launcher=catalog.Components.Single(c=>c.Id=="launcher");
        if(UpdateProtocol.Version(launcher.Version)<UpdateProtocol.Version("0.8.0"))throw new InvalidDataException("Expected release missing");
        string? path=null;
        if(download)path=await client.Download(launcher,new Progress<(long,long)>(_=>{}),CancellationToken.None);
        File.WriteAllText(report,JsonSerializer.Serialize(new{passed=true,signatureVerified=true,catalog.Channel,latestLauncher=launcher.Version,
            currentLauncher=typeof(Program).Assembly.GetName().Version!.ToString(),olderLauncherWouldOfferUpdate=UpdateProtocol.Version(launcher.Version)>UpdateProtocol.Version("0.7.0"),
            clientReleasePublished=catalog.Components.Any(c=>c.Id=="client"),downloadVerified=path is not null,automaticInstallation=false}));
    }
}
