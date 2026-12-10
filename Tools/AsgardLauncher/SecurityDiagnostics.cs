using System.Reflection;
using System.Text.Json;
using Asgard.Companion;

namespace AsgardLauncher;

internal static class SecurityDiagnostics
{
    private sealed class Api:ICompanionSecurityClient
    {
        public bool Enabled;public int Changes;public string LastPassword="";
        public Task<CompanionSecurityStatus> SecurityStatus(CancellationToken ct)=>Task.FromResult(new CompanionSecurityStatus(Enabled,Enabled?10:0));
        public Task<CompanionSecurityResult> SecurityChange(string operation,CompanionSecurityRequest request,CancellationToken ct)
        {
            Changes++;
            if(operation=="password"){LastPassword=request.NewPassword;return Task.FromResult(new CompanionSecurityResult(true,"Password changed. Other Companion sessions and pending game tickets are invalidated."));}
            if(operation=="mfa-start")return Task.FromResult(new CompanionSecurityResult(true,"Add this key to your authenticator, then confirm an 8-digit code. MFA is not active yet.","GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ","otpauth://totp/AsgardAge:Example?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&issuer=AsgardAge&digits=8&period=30"));
            if(operation=="mfa-enable"){Enabled=true;return Task.FromResult(new CompanionSecurityResult(true,"MFA enabled. Save these recovery codes now; they are shown only once.",RecoveryCodes:Enumerable.Repeat("EXAMPLE0-EXAMPLE0-EXAMPLE0",10).ToArray()));}
            if(operation=="mfa-disable")Enabled=false;
            return Task.FromResult(new CompanionSecurityResult(true,"MFA disabled for this account."));
        }
    }
    private static T Field<T>(object instance,string name)=>(T)instance.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(instance)!;
    public static void Run(string output,string? preview=null,string language="en")
    {
        try
        {
            foreach(var lang in preview is null?new[]{"en","de"}:new[]{language})
            {
                UiText.SetLanguage(lang);var api=new Api();var saved="";var errors=0;
                using var host=new Form{ClientSize=new(1250,900),Location=new(-20000,-20000),StartPosition=FormStartPosition.Manual,ShowInTaskbar=false};
                using var pane=new SecurityPane(api,_=>errors++,p=>saved=p);host.Controls.Add(pane);host.Show();Application.DoEvents();
                pane.LoadOnce().GetAwaiter().GetResult();
                Field<TextBox>(pane,"_current").Text="current-test-password";Field<TextBox>(pane,"_new").Text="new-test-password";Field<TextBox>(pane,"_repeat").Text="different";
                Field<Button>(pane,"_change").PerformClick();Application.DoEvents();if(api.Changes!=0)throw new InvalidOperationException("Mismatched password submitted");
                Field<TextBox>(pane,"_repeat").Text="new-test-password";Field<Button>(pane,"_change").PerformClick();Application.DoEvents();
                if(api.LastPassword!="new-test-password"||saved!="new-test-password"||Field<TextBox>(pane,"_new").Text.Length!=0||Field<TextBox>(pane,"_current").Text.Length!=0)throw new InvalidOperationException("Password completion/credential callback failed");
                Field<TextBox>(pane,"_current").Text="current-test-password";Field<Button>(pane,"_start").PerformClick();Application.DoEvents();
                var qr=Field<PictureBox>(pane,"_qr");if(qr.Image is null||qr.Image.Width<100||api.Enabled||!Field<Button>(pane,"_enable").Enabled)throw new InvalidOperationException("Local QR enrollment is missing or enabled too early");
                if(preview is not null){using var frame=new Bitmap(host.Width,host.Height);host.DrawToBitmap(frame,host.ClientRectangle);frame.Save(preview);}
                Field<TextBox>(pane,"_factor").Text="12345678";Field<Button>(pane,"_enable").PerformClick();Application.DoEvents();
                if(!api.Enabled||Field<TextBox>(pane,"_secret").Text.Length!=0||qr.Image is not null||Field<TextBox>(pane,"_recovery").Lines.Length!=10)throw new InvalidOperationException("MFA confirmation or one-time recovery presentation failed");
                Field<TextBox>(pane,"_current").Text="current-test-password";Field<TextBox>(pane,"_factor").Text="12345678";Field<Button>(pane,"_disable").PerformClick();Application.DoEvents();
                if(api.Enabled||Field<TextBox>(pane,"_recovery").Text.Length!=0||errors!=0)throw new InvalidOperationException("MFA disable/cleanup failed");
            }
            File.WriteAllText(output,JsonSerializer.Serialize(new{passed=true,languages=preview is null?2:1,localQr=true,mfaOptIn=true,passwordsCleared=true,savedPasswordUpdated=true,recoveryShownOnlyAfterConfirmation=true,disabledRecoveryCleared=true,launchCalls=0,tradeCalls=0}));
        }
        catch(Exception ex){File.WriteAllText(output,JsonSerializer.Serialize(new{passed=false,error=ex.ToString()}));Environment.ExitCode=1;}
        finally{UiText.SetLanguage("en");}
    }
}
