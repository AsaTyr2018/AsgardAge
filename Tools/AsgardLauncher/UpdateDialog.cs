namespace AsgardLauncher;

internal sealed class UpdateDialog : Form
{
    private readonly CancellationTokenSource _lifetime=new();
    private readonly UpdateClient _client;
    private bool _released;
    internal UpdateDialog(UpdateClient client,UpdateCatalog catalog,string gamePath)
    {
        _client=client;Text=UiText.T("AsgardAge updates");ClientSize=new(820,640);MinimumSize=new(700,500);StartPosition=FormStartPosition.CenterParent;
        BackColor=Color.FromArgb(12,27,34);ForeColor=Color.FromArgb(233,239,230);Font=new("Segoe UI",11);
        var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new(24)};Controls.Add(panel);
        panel.Controls.Add(new Label{Text=UiText.T("Verified update releases"),AutoSize=true,Font=new("Georgia",24),ForeColor=Color.FromArgb(222,191,131)});
        var launcher=typeof(Program).Assembly.GetName().Version!.ToString();var installedClient=UpdateClient.InstalledClient(gamePath);
        panel.Controls.Add(new Label{Text=UiText.F($"Installed launcher: {launcher}"),AutoSize=true});
        panel.Controls.Add(new Label{Text=installedClient is null?UiText.T("Client release is not recorded. No client update is assumed."):UiText.F($"Installed client release: {installedClient}"),AutoSize=true,MaximumSize=new(720,0)});
        foreach(var component in catalog.Components)
        {
            var installed=component.Id=="launcher"?launcher:installedClient;var newer=installed is null||UpdateProtocol.Version(component.Version)>UpdateProtocol.Version(installed);
            var box=new FlowLayoutPanel{FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,Width=740,Padding=new(16),Margin=new(0,16,0,0),BackColor=Color.FromArgb(21,45,52)};
            box.Controls.Add(new Label{Text=component.Id.ToUpperInvariant()+" · "+component.Version,AutoSize=true,Font=new("Segoe UI",15,FontStyle.Bold)});
            box.Controls.Add(new Label{Text=UiText.Language=="de"?component.Notes.De:component.Notes.En,AutoSize=true,MaximumSize=new(690,0)});
            var status=new Label{Text=newer?UiText.T("A newer release is available."):UiText.T("This component is up to date."),AutoSize=true,MaximumSize=new(690,0)};box.Controls.Add(status);
            var bar=new ProgressBar{Width=690,Height=18,Maximum=1000};box.Controls.Add(bar);
            TextBox? downloadPin=null;
            if(component.Id=="launcher")
            {
                box.Controls.Add(new Label{Text="Download access PIN",AutoSize=true});
                downloadPin=new TextBox{Width=240,UseSystemPasswordChar=true,MaxLength=32};box.Controls.Add(downloadPin);
            }
            var button=new Button{Text=UiText.T("DOWNLOAD UPDATE"),Width=240,Height=38,Enabled=newer&&component.Package is not null};box.Controls.Add(button);
            button.Click+=async(_,_)=>
            {
                if(MessageBox.Show(this,UiText.T("Download this verified update package?"),Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                button.Enabled=false;
                try
                {
                    if(!string.IsNullOrEmpty(downloadPin?.Text))_client.AuthorizeDownloads(downloadPin.Text);
                    var progress=new Progress<(long Current,long Total)>(p=>{if(IsDisposed)return;bar.Value=(int)Math.Clamp(p.Current*1000/p.Total,0,1000);status.Text=UiText.F($"Downloaded {p.Current:N0} / {p.Total:N0} bytes");});
                    var path=await _client.Download(component,progress,_lifetime.Token);
                    if(!IsDisposed){status.Text=UiText.T("Package downloaded and verified. Automatic installation is not enabled yet.");MessageBox.Show(this,status.Text+"\n\n"+path,Text,MessageBoxButtons.OK,MessageBoxIcon.Information);}
                }
                catch(OperationCanceledException) when(_lifetime.IsCancellationRequested){}
                catch(Exception ex){if(!IsDisposed){status.Text=ex.Message;button.Enabled=true;}}
            };
            panel.Controls.Add(box);
        }
        if(!catalog.Components.Any(c=>c.Id=="client"))panel.Controls.Add(new Label{Text=UiText.T("No client patch release has been published yet."),AutoSize=true,MaximumSize=new(720,0),Margin=new(0,16,0,0)});
        UiText.Attach(this);
    }
    protected override void Dispose(bool disposing){if(disposing&&!_released){_released=true;_lifetime.Cancel();_lifetime.Dispose();}base.Dispose(disposing);}
}
