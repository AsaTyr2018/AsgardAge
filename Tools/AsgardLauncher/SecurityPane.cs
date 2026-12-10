using Asgard.Companion;
using QRCoder;

namespace AsgardLauncher;

internal interface ICompanionSecurityClient
{
    Task<CompanionSecurityStatus> SecurityStatus(CancellationToken ct);
    Task<CompanionSecurityResult> SecurityChange(string operation,CompanionSecurityRequest request,CancellationToken ct);
}
internal sealed class SecurityPane : UserControl
{
    private readonly ICompanionSecurityClient _api;
    private readonly Action<Exception> _error;
    private readonly Action<string> _passwordChanged;
    private readonly CancellationTokenSource _lifetime=new();
    private readonly TextBox _current=new(){UseSystemPasswordChar=true},_new=new(){UseSystemPasswordChar=true},
        _repeat=new(){UseSystemPasswordChar=true},_factor=new(){UseSystemPasswordChar=true,MaxLength=40},
        _secret=new(){ReadOnly=true},_recovery=new(){ReadOnly=true,Multiline=true,Height=170,ScrollBars=ScrollBars.Vertical};
    private readonly Label _state=new(){AutoSize=true},_status=new(){AutoSize=true,MaximumSize=new(820,0)};
    private readonly PictureBox _qr=new(){Size=new(220,220),SizeMode=PictureBoxSizeMode.Zoom,Visible=false,BackColor=Color.White};
    private readonly Button _start=new(),_enable=new(),_disable=new(),_regenerate=new(),_change=new();
    private bool _loaded,_busy,_disposed;
    private static readonly Color Ink=Color.FromArgb(12,27,34),Gold=Color.FromArgb(222,191,131),Paper=Color.FromArgb(233,239,230);
    internal SecurityPane(ICompanionSecurityClient api,Action<Exception> error,Action<string> passwordChanged)
    {
        _api=api;_error=error;_passwordChanged=passwordChanged;Dock=DockStyle.Fill;AutoScroll=true;BackColor=Ink;ForeColor=Paper;DoubleBuffered=true;
        var root=new SmoothTable{Dock=DockStyle.Top,AutoSize=true,ColumnCount=1,Padding=new(4,8,4,20)};
        root.ColumnStyles.Add(new(SizeType.Percent,100));Controls.Add(root);var row=0;
        void Add(Control c){c.Margin=new(0,0,0,16);root.Controls.Add(c,0,row++);}
        Add(new Label{Text="Account security",AutoSize=true,Font=new("Georgia",24,FontStyle.Bold),ForeColor=Gold});
        Add(new Label{Text="Change your password or protect your account with optional authenticator MFA.",AutoSize=true});Add(_state);
        var credentials=new FlowLayoutPanel{AutoSize=true,WrapContents=true,Dock=DockStyle.Top};
        credentials.Controls.Add(FieldGroup("CURRENT PASSWORD",_current));credentials.Controls.Add(FieldGroup("AUTHENTICATOR / RECOVERY CODE (IF ENABLED)",_factor));_current.MaxLength=256;_factor.MaxLength=40;Add(credentials);
        var cards=new FlowLayoutPanel{AutoSize=true,WrapContents=true,Dock=DockStyle.Top};Add(cards);
        var password=Card("Password");password.Controls.Add(FieldGroup("NEW PASSWORD · 12–128 characters",_new));password.Controls.Add(FieldGroup("REPEAT NEW PASSWORD",_repeat));
        Style(_change,"CHANGE PASSWORD");password.Controls.Add(_change);cards.Controls.Add(password);
        var mfa=Card("Optional MFA");
        mfa.Controls.Add(new Label{Text="Use an authenticator app with 8-digit TOTP codes. Keep recovery codes somewhere safe.",AutoSize=true,MaximumSize=new(350,0)});
        Style(_start,"SET UP AUTHENTICATOR");mfa.Controls.Add(_start);mfa.Controls.Add(_qr);
        mfa.Controls.Add(FieldGroup("MANUAL SETUP KEY",_secret));Style(_enable,"CONFIRM AND ENABLE MFA");mfa.Controls.Add(_enable);
        Style(_regenerate,"NEW RECOVERY CODES");mfa.Controls.Add(_regenerate);Style(_disable,"DISABLE MFA");mfa.Controls.Add(_disable);
        mfa.Controls.Add(FieldGroup("RECOVERY CODES · SHOWN ONCE",_recovery));cards.Controls.Add(mfa);Add(_status);
        _status.ForeColor=Gold;
        _change.Click+=async(_,_)=>
        {if(_new.Text!=_repeat.Text){Message("The passwords do not match.");return;}await Change("password");};
        _start.Click+=async(_,_)=>await Change("mfa-start");_enable.Click+=async(_,_)=>await Change("mfa-enable");
        _disable.Click+=async(_,_)=>await Change("mfa-disable");_regenerate.Click+=async(_,_)=>await Change("mfa-recovery");
        foreach(var b in Buttons())b.Enabled=false;UiText.Attach(this);
    }
    private static FlowLayoutPanel Card(string title)
    {
        var box=new FlowLayoutPanel{FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,Width=390,Padding=new(16),Margin=new(0,0,18,16),BackColor=Color.FromArgb(21,45,52)};
        box.Controls.Add(new Label{Text=title,AutoSize=true,Font=new("Segoe UI",16,FontStyle.Bold),ForeColor=Gold,Margin=new(0,0,0,16)});return box;
    }
    private static Control FieldGroup(string title,TextBox field)
    {
        var box=new FlowLayoutPanel{FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,Width=355,Margin=new(0,0,18,12)};
        box.Controls.Add(new Label{Text=title,AutoSize=true,MaximumSize=new(350,0),ForeColor=Paper});field.Width=350;field.MaxLength=field.ReadOnly?32767:128;
        field.BackColor=Color.FromArgb(229,234,224);field.ForeColor=Ink;field.Font=new(field.ReadOnly?"Consolas":"Segoe UI",11);box.Controls.Add(field);return box;
    }
    private static void Style(Button b,string title){b.Text=title;b.Width=350;b.Height=42;b.FlatStyle=FlatStyle.Flat;b.BackColor=Gold;b.ForeColor=Ink;b.UseMnemonic=false;b.Margin=new(0,4,0,12);}
    private Button[] Buttons()=>[_change,_start,_enable,_disable,_regenerate];
    private void Message(string text){if(!IsDisposed)_status.Text=UiText.T(text);}
    internal async Task LoadOnce(){if(_loaded||_busy)return;_loaded=true;try{await RefreshStatus();}catch(Exception ex){if(!IsDisposed){_loaded=false;_error(ex);}}}
    private async Task RefreshStatus()
    {
        var status=await _api.SecurityStatus(_lifetime.Token);if(IsDisposed)return;
        _state.Text=status.MfaEnabled?UiText.F($"MFA enabled · {status.RecoveryCodesRemaining} recovery codes remaining"):UiText.T("MFA is optional and currently disabled.");
        _start.Enabled=!status.MfaEnabled;_enable.Enabled=!status.MfaEnabled&&_secret.Text.Length>0;
        _disable.Enabled=_regenerate.Enabled=status.MfaEnabled;_change.Enabled=true;
    }
    private async Task Change(string operation)
    {
        if(_busy)return;
        if(_current.Text.Length==0){Message("Enter your current password to continue.");return;}
        _busy=true;foreach(var b in Buttons())b.Enabled=false;Message("Updating account security …");
        try
        {
            var result=await _api.SecurityChange(operation,new(_current.Text,_new.Text,_factor.Text.Trim()),_lifetime.Token);if(IsDisposed)return;
            Message(result.Message);if(!result.Success)return;
            if(operation=="password")
            {
                try{_passwordChanged(_new.Text);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
                {Message("Password changed. Enter the new password at your next sign-in; saved password could not be updated.");}
                _new.Clear();_repeat.Clear();
            }
            if(result.SetupSecret.Length>0)
            {
                _secret.Text=result.SetupSecret;using var data=QRCodeGenerator.GenerateQrCode(result.SetupUri,QRCodeGenerator.ECCLevel.M);
                using var renderer=new PngByteQRCode(data);using var stream=new MemoryStream(renderer.GetGraphic(5));using var image=Image.FromStream(stream);
                _qr.Image?.Dispose();_qr.Image=new Bitmap(image);_qr.Visible=true;
            }
            if(result.RecoveryCodes is {Length:>0})_recovery.Lines=result.RecoveryCodes;
            if(operation is "mfa-enable" or "mfa-disable")
            {_secret.Clear();_qr.Image?.Dispose();_qr.Image=null;_qr.Visible=false;}
            if(operation=="mfa-disable")_recovery.Clear();
            if(operation!="mfa-start")_current.Clear();_factor.Clear();
        }
        catch(Exception ex){if(!IsDisposed&&!_lifetime.IsCancellationRequested)_error(ex);}
        finally
        {
            _busy=false;
            if(!IsDisposed)try{await RefreshStatus();}catch(Exception ex){if(!IsDisposed&&!_lifetime.IsCancellationRequested)_error(ex);}
        }
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing&&!_disposed){_disposed=true;_lifetime.Cancel();_qr.Image?.Dispose();_lifetime.Dispose();}
        base.Dispose(disposing);
    }
}
