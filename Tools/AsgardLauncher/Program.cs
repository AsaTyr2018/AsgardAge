namespace AsgardLauncher;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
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
        if (args.Length > 1 && args[0] == "--preview") { form.RenderPreview(args[1], args.ElementAtOrDefault(2) ?? "auctions",args.ElementAtOrDefault(3),args.ElementAtOrDefault(4),args.ElementAtOrDefault(5)??"en");return; }
        Application.Run(form);
    }
}
