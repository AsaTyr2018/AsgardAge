namespace AsgardLauncher;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if(args.Length==2&&args[0] is "--intro-test" or "--intro-playback-test")
        {try{if(args[0]=="--intro-test")IntroDiagnostics.Smoke(args[1]);else IntroDiagnostics.Playback(args[1]);}catch(Exception ex){File.WriteAllText(args[1],System.Text.Json.JsonSerializer.Serialize(new{passed=false,error=ex.GetType().Name,message=ex.Message}));Environment.ExitCode=1;}return;}
        if(args.Length==2&&args[0]=="--client-source-test")
        {try{Task.Run(()=>GoogleDriveDiagnostics.Check(args[1])).GetAwaiter().GetResult();}catch(Exception ex){File.WriteAllText(args[1],System.Text.Json.JsonSerializer.Serialize(new{passed=false,error=ex.GetType().Name,message=ex.Message}));Environment.ExitCode=1;}return;}
        if(args.Length==3&&args[0]=="--client-install-preview"){using var preview=new ClientInstallDialog(true);preview.RenderPreview(args[1],args[2]);return;}
        if(args.Length==2&&args[0]=="--client-install-test")
        {try{Task.Run(()=>ClientInstallDiagnostics.Run(args[1])).GetAwaiter().GetResult();}catch(Exception ex){File.WriteAllText(args[1],System.Text.Json.JsonSerializer.Serialize(new{passed=false,error=ex.GetType().Name,message=ex.Message}));Environment.ExitCode=1;}return;}
        if(args.Length==2&&args[0]=="--update-ui-test"){UpdateDiagnostics.Ui(args[1]);return;}
        if(args.Length==2&&args[0] is "--update-live-test" or "--update-download-test")
        {try{Task.Run(()=>UpdateDiagnostics.Live(args[1],args[0]=="--update-download-test")).GetAwaiter().GetResult();}catch(Exception ex){File.WriteAllText(args[1],System.Text.Json.JsonSerializer.Serialize(new{passed=false,error=ex.GetType().Name,message=ex.Message}));Environment.ExitCode=1;}return;}
        if(args.Length==2&&args[0]=="--workspace-test"){WorkspaceDiagnostics.Run(args[1]);return;}
        if(args.Length==2&&args[0]=="--registration-test"){RegistrationDiagnostics.Run(args[1]);return;}
        if(args.Length==2&&args[0]=="--security-test"){SecurityDiagnostics.Run(args[1]);return;}
        if(args.Length==4&&args[0]=="--security-preview"){SecurityDiagnostics.Run(args[1],args[2],args[3]);return;}
        if(args.Length==2&&args[0]=="--browse-live-test")
        {try{WorkspaceDiagnostics.BrowseLive(args[1]).GetAwaiter().GetResult();}catch(Exception ex){File.WriteAllText(args[1],System.Text.Json.JsonSerializer.Serialize(new{passed=false,error=ex.GetType().Name,message=ex.Message}));Environment.ExitCode=1;}return;}
        if(args.Length==2&&args[0]=="--language-test"){CompanionDiagnostics.LanguageTest(args[1]);return;}
        if(args.Length==2&&args[0]=="--set-game-language"){ClientLocale.Apply(args[1]);return;}
        if(args.Length==3&&args[0]=="--route-check"){CompanionDiagnostics.RouteCheck(args[1],args[2]);return;}
        if (args.Length > 0 && args[0] == "--selftest") { CompanionDiagnostics.SelfTest(args.ElementAtOrDefault(1));return; }
        if (args.Length > 1 && args[0] == "--live-test")
        {
            try { CompanionDiagnostics.LiveTest(args[1]).GetAwaiter().GetResult(); }
            catch (Exception ex) { File.WriteAllText(args[1], System.Text.Json.JsonSerializer.Serialize(new { error = ex.GetType().Name, message = ex.Message }));Environment.ExitCode = 1; }
            return;
        }
        using var form = new LauncherForm(args.Length > 0 && args[0] == "--preview");
        if (args.Length > 1 && args[0] == "--preview") { form.RenderPreview(args[1], args.ElementAtOrDefault(2) ?? "auctions",args.ElementAtOrDefault(3),args.ElementAtOrDefault(4),args.ElementAtOrDefault(5)??"en",int.TryParse(args.ElementAtOrDefault(6),out var width)?width:1280,int.TryParse(args.ElementAtOrDefault(7),out var height)?height:800,args.ElementAtOrDefault(8)??"z9");return; }
        Application.Run(form);
    }
}
