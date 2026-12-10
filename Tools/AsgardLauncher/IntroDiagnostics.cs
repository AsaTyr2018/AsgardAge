using System.Text.Json;

namespace AsgardLauncher;

internal static class IntroDiagnostics
{
    internal static void Smoke(string reportFile)
    {
        using var altered=new MemoryStream(new byte[]{1,2,3});
        if(IntroPlayer.Matches(altered))throw new IOException("Unreviewed media accepted");
        var legacy=JsonSerializer.Deserialize<CompanionSettings>("{\"Username\":\"test\",\"RememberPassword\":false,\"GamePath\":\"game.exe\"}")!;
        if(!legacy.ShowStartupTrailer)throw new IOException("Legacy settings disable the new intro");
        var previous=UiText.Language;UiText.SetLanguage("de");
        var translated=UiText.T("Skip intro")=="Intro überspringen"&&UiText.T("Play the startup trailer")=="Starttrailer abspielen";UiText.SetLanguage(previous);
        if(!translated)throw new IOException("Missing intro translations");
        if(!File.Exists(IntroPlayer.AssetPath)&&IntroPlayer.Play().Outcome!="Unavailable")throw new IOException("Missing-media fallback failed");
        File.WriteAllText(reportFile,JsonSerializer.Serialize(new{passed=true,legacySettingsCompatible=true,unknownMediaRejected=true,translations=true,mediaBundled=File.Exists(IntroPlayer.AssetPath),runtimePlaybackChecked=false}));
    }
    internal static void Playback(string reportFile)
    {
        var completed=IntroPlayer.Play(diagnostic:true);
        if(completed.Outcome!="Completed"||!completed.Opened||!completed.Advanced||!completed.HasAudio||completed.Width!=1280||completed.Height!=720||Math.Abs(completed.Duration-60.1667)>1)throw new IOException("Native media completion failed: "+JsonSerializer.Serialize(completed));
        var button=IntroPlayer.Play(diagnostic:true,exercise:"button");
        var escape=IntroPlayer.Play(diagnostic:true,exercise:"escape");
        if(button.Outcome!="Skipped"||!button.Advanced||escape.Outcome!="Skipped"||!escape.Advanced)throw new IOException("Skip control failed");
        File.WriteAllText(reportFile,JsonSerializer.Serialize(new{passed=true,completed,button,escape,testMuted=true,gameStarted=false,launchTicketRequested=false}));
    }
}
