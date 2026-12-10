using System.Reflection;
using System.Text.Json;
using Asgard.Companion;

namespace AsgardLauncher;

internal static class RegistrationDiagnostics
{
    private sealed class Api : ICompanionRegistrationClient
    {
        public int Starts,Verifications;public string Username="";
        public Task<CompanionRegistrationResult> Register(CompanionRegistration request,CancellationToken ct)
        {Starts++;Username=request.Username;return Task.FromResult(new CompanionRegistrationResult(true,"Check your email and enter the 8-digit verification code.",new string('A',64),DateTimeOffset.UtcNow.AddMinutes(30)));}
        public Task<CompanionRegistrationResult> VerifyRegistration(CompanionRegistrationConfirmation request,CancellationToken ct)
        {Verifications++;return Task.FromResult(new CompanionRegistrationResult(true,"Email verified. Your account is ready. Sign in to play."));}
    }
    private static T Field<T>(object instance,string name)=>(T)instance.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(instance)!;
    public static void Run(string output)
    {
        try
        {
            foreach(var language in new[]{"en","de"})
            {
                UiText.SetLanguage(language);var api=new Api();using var form=new RegistrationForm(api);
                form.StartPosition=FormStartPosition.Manual;form.Location=new(-20000,-20000);form.ShowInTaskbar=false;
                form.Show();Application.DoEvents();
                Field<TextBox>(form,"_username").Text="NewPlayer";Field<TextBox>(form,"_email").Text="player@example.invalid";
                Field<TextBox>(form,"_password").Text="a-long-test-password";Field<TextBox>(form,"_repeat").Text="different";
                Field<Button>(form,"_create").PerformClick();Application.DoEvents();
                if(api.Starts!=0)throw new InvalidOperationException("Mismatched password submitted");
                Field<TextBox>(form,"_repeat").Text="a-long-test-password";Field<Button>(form,"_create").PerformClick();Application.DoEvents();
                if(api.Starts!=1||Field<TextBox>(form,"_password").Text.Length!=0||Field<TextBox>(form,"_repeat").Text.Length!=0||!Field<SmoothTable>(form,"_verification").Visible)
                    throw new InvalidOperationException("Verification step or password clearing failed");
                Field<TextBox>(form,"_code").Text="bad";Field<Button>(form,"_confirm").PerformClick();Application.DoEvents();
                if(api.Verifications!=0)throw new InvalidOperationException("Malformed verification code submitted");
                Field<TextBox>(form,"_code").Text="12345678";Field<Button>(form,"_confirm").PerformClick();Application.DoEvents();
                if(api.Verifications!=1||form.RegisteredUsername!="NewPlayer")throw new InvalidOperationException("Successful verification did not return to sign in");
            }
            File.WriteAllText(output,JsonSerializer.Serialize(new{passed=true,languages=2,passwordMismatchRejected=true,passwordsClearedAfterSend=true,malformedCodeRejected=true,verificationReturnsToSignIn=true,gameLaunches=0,trades=0}));
        }
        catch(Exception ex){File.WriteAllText(output,JsonSerializer.Serialize(new{passed=false,error=ex.ToString()}));Environment.ExitCode=1;}
        finally{UiText.SetLanguage("en");}
    }
}
