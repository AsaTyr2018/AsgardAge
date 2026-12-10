using Asgard.Companion;

namespace AsgardLauncher;

internal interface ICompanionRegistrationClient
{
    Task<CompanionRegistrationResult> Register(CompanionRegistration request,CancellationToken ct);
    Task<CompanionRegistrationResult> VerifyRegistration(CompanionRegistrationConfirmation request,CancellationToken ct);
}

internal sealed class RegistrationForm : Form
{
    private readonly ICompanionRegistrationClient _api;
    private readonly CancellationTokenSource _lifetime=new();
    private readonly TextBox _username=new(),_email=new(),_password=new(){UseSystemPasswordChar=true},
        _repeat=new(){UseSystemPasswordChar=true},_code=new(){MaxLength=8};
    private readonly Label _status=new(){AutoSize=false,Height=88,Width=350};
    private readonly Label _destination=new(){AutoSize=false,Height=68,Width=350};
    private readonly Button _create=new(),_confirm=new();
    private readonly SmoothTable _details=new(),_verification=new();
    private string _registrationId="";
    private bool _busy;
    private bool _released;
    internal string RegisteredUsername {get;private set;}="";
    private static readonly Color Ink=Color.FromArgb(12,27,34),Gold=Color.FromArgb(222,191,131),Paper=Color.FromArgb(233,239,230);
    internal RegistrationForm(ICompanionRegistrationClient api,Image? art=null)
    {
        _api=api;Text="AsgardAge · Create account";ClientSize=new(860,700);MinimumSize=new(760,640);
        StartPosition=FormStartPosition.CenterParent;BackColor=Ink;ForeColor=Paper;Font=new("Segoe UI",10);
        DoubleBuffered=true;BackgroundImage=art;BackgroundImageLayout=ImageLayout.Zoom;
        var panel=new SmoothPanel{Dock=DockStyle.Right,Width=430,BackColor=Ink,Padding=new(28,24,28,24),AutoScroll=true};
        Controls.Add(panel);
        foreach(var table in new[]{_details,_verification})
        {table.Dock=DockStyle.Top;table.AutoSize=true;table.ColumnCount=1;table.ColumnStyles.Add(new(SizeType.Percent,100));}
        var row=0;
        void Add(Control control){control.Margin=new(0,0,0,10);_details.Controls.Add(control,0,row++);}
        Add(Heading("Join AsgardAge"));Add(TextLabel("Create a game account. Confirm your email before signing in.",60));
        Add(TextLabel("GAME ACCOUNT"));Add(Field(_username));_username.MaxLength=32;
        Add(TextLabel("EMAIL ADDRESS"));Add(Field(_email));_email.MaxLength=128;
        Add(TextLabel("PASSWORD · 12–128 characters"));Add(Field(_password));_password.MaxLength=128;
        Add(TextLabel("REPEAT PASSWORD"));Add(Field(_repeat));_repeat.MaxLength=128;
        StyleButton(_create,"SEND VERIFICATION CODE",true);Add(_create);
        var cancel=new Button();StyleButton(cancel,"BACK TO SIGN IN");Add(cancel);cancel.Click+=(_,_)=>Close();
        _status.ForeColor=Gold;Add(_status);
        row=0;
        void Verify(Control control){control.Margin=new(0,0,0,14);_verification.Controls.Add(control,0,row++);}
        Verify(Heading("Verify your email"));Verify(_destination);Verify(TextLabel("8-DIGIT CODE"));Verify(Field(_code));
        StyleButton(_confirm,"VERIFY AND CREATE ACCOUNT",true);Verify(_confirm);
        var again=new Button();StyleButton(again,"START AGAIN");Verify(again);
        again.Click+=(_,_)=>{if(_busy)return;_registrationId="";_code.Clear();_verification.Visible=false;_details.Visible=true;_details.Controls.Add(_status);_status.Text="";AcceptButton=_create;};
        var back=new Button();StyleButton(back,"BACK TO SIGN IN");Verify(back);back.Click+=(_,_)=>Close();
        panel.Controls.Add(_verification);panel.Controls.Add(_details);_verification.Visible=false;
        _create.Click+=async(_,_)=>await RequestCode();_confirm.Click+=async(_,_)=>await ConfirmCode();
        FormClosing+=(_,_)=>{if(!_released)_lifetime.Cancel();};
        AcceptButton=_create;UiText.Attach(this);
    }
    private static Label Heading(string text)=>new(){Text=text,AutoSize=true,Font=new("Georgia",24,FontStyle.Bold),ForeColor=Gold};
    private static Label TextLabel(string text,int height=26)=>new(){Text=text,AutoSize=false,Width=350,Height=height,ForeColor=Paper};
    private static TextBox Field(TextBox field)
    {field.Width=350;field.Font=new("Segoe UI",12);field.BackColor=Color.FromArgb(229,234,224);field.ForeColor=Ink;return field;}
    private static void StyleButton(Button button,string text,bool primary=false)
    {button.Text=text;button.Width=350;button.Height=44;button.FlatStyle=FlatStyle.Flat;button.BackColor=primary?Gold:Ink;button.ForeColor=primary?Ink:Paper;button.UseMnemonic=false;}
    private void Status(string text){if(!IsDisposed)_status.Text=UiText.T(text);}
    private async Task RequestCode()
    {
        if(_busy)return;
        if(_password.Text!=_repeat.Text){Status("The passwords do not match.");return;}
        var request=new CompanionRegistration(_username.Text.Trim(),_email.Text.Trim(),_password.Text,UiText.Language);
        if(request.Username.Length is <3 or >32||request.Username.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='_')||
           request.Password.Length is <12 or >128||request.Email.Length is <3 or >128)
        {Status("Use 3–32 letters, digits or underscores, a valid email and a 12–128 character password.");return;}
        _busy=true;_create.Enabled=false;Status("Sending verification email …");
        try
        {
            var result=await _api.Register(request,_lifetime.Token);if(IsDisposed)return;Status(result.Message);
            if(!result.Success)return;
            if(result.RegistrationId.Length!=64||result.ExpiresAt is null)throw new InvalidOperationException("Invalid registration response.");
            _registrationId=result.RegistrationId;_password.Clear();_repeat.Clear();
            _destination.Text=UiText.F($"Code sent to {request.Email}. Valid for 30 minutes. Check your spam folder too.");
            _details.Visible=false;_verification.Visible=true;_verification.Controls.Add(_status);AcceptButton=_confirm;_code.Focus();
        }
        catch(Exception ex) when(ex is HttpRequestException or InvalidOperationException or OperationCanceledException)
        {if(!_lifetime.IsCancellationRequested)Status("Registration is currently unavailable.");}
        finally{_busy=false;if(!IsDisposed)_create.Enabled=true;}
    }
    private async Task ConfirmCode()
    {
        if(_busy)return;
        if(_code.Text.Length!=8||!_code.Text.All(char.IsAsciiDigit)){Status("Enter the 8-digit code from your verification email.");return;}
        _busy=true;_confirm.Enabled=false;Status("Verifying email …");
        try
        {
            var result=await _api.VerifyRegistration(new(_registrationId,_code.Text),_lifetime.Token);if(IsDisposed)return;
            Status(result.Message);if(!result.Success)return;
            RegisteredUsername=_username.Text.Trim();DialogResult=DialogResult.OK;Close();
        }
        catch(Exception ex) when(ex is HttpRequestException or InvalidOperationException or OperationCanceledException)
        {if(!_lifetime.IsCancellationRequested)Status("Registration is currently unavailable.");}
        finally{_busy=false;if(!IsDisposed)_confirm.Enabled=true;}
    }
    protected override void Dispose(bool disposing)
    {if(disposing&&!_released){_released=true;_lifetime.Cancel();_password.Clear();_repeat.Clear();_lifetime.Dispose();}base.Dispose(disposing);}
}
