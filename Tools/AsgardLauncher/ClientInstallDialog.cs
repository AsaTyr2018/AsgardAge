namespace AsgardLauncher;

internal sealed class ClientInstallDialog : Form
{
    private readonly UpdateClient _updates=new();
    private readonly TextBox _destination=new(){Width=560},_archive=new(){Width=560,ReadOnly=true};
    private readonly Label _description=new(){AutoSize=false,Height=88,Dock=DockStyle.Fill},_status=new(){AutoSize=false,Height=58,Dock=DockStyle.Fill};
    private readonly ProgressBar _progress=new(){Dock=DockStyle.Fill,Height=20};
    private readonly Button _install=Action("INSTALL CLIENT",true),_cancel=Action("Close");
    private readonly CancellationTokenSource _lifetime=new();
    private ClientInstallCatalog? _catalog;private bool _running;
    internal string? GamePath {get;private set;}
    internal ClientInstallDialog(bool preview=false)
    {
        Text="AsgardAge · Client installation";ClientSize=new(860,660);MinimumSize=new(790,680);StartPosition=FormStartPosition.CenterParent;
        BackColor=Color.FromArgb(12,27,34);ForeColor=Color.FromArgb(233,239,230);Font=new("Segoe UI",10);
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new(24),ColumnCount=1,RowCount=11};layout.ColumnStyles.Add(new(SizeType.Percent,100));
        foreach(var h in new[]{46,88,26,44,26,44,44,42,58,25,48})layout.RowStyles.Add(new(SizeType.Absolute,h));
        layout.Controls.Add(new Label{Text="Your journey starts here",AutoSize=true,Font=new("Georgia",23),ForeColor=Color.FromArgb(222,191,131)},0,0);
        _description.Text="Loading verified installation details…";layout.Controls.Add(_description,0,1);
        layout.Controls.Add(new Label{Text="Installation folder",AutoSize=true},0,2);
        _destination.Text=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AsgardAge","Game");
        var folderRow=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};folderRow.Controls.Add(_destination);
        var browse=Action("Browse…");browse.Click+=(_,_)=>{using var f=new FolderBrowserDialog{Description=UiText.T("Choose a new or empty installation folder."),SelectedPath=_destination.Text,UseDescriptionForTitle=true};if(f.ShowDialog(this)==DialogResult.OK)_destination.Text=f.SelectedPath;};folderRow.Controls.Add(browse);layout.Controls.Add(folderRow,0,3);
        layout.Controls.Add(new Label{Text="Existing client archive (optional)",AutoSize=true},0,4);
        var archiveRow=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};archiveRow.Controls.Add(_archive);var archive=Action("Choose .7z");archive.Click+=(_,_)=>{using var f=new OpenFileDialog{Filter="ArcheAge client archive|*.7z",CheckFileExists=true};if(f.ShowDialog(this)==DialogResult.OK)_archive.Text=f.FileName;};archiveRow.Controls.Add(archive);layout.Controls.Add(archiveRow,0,5);
        var reuse=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};var clear=Action("Download instead");clear.Width=180;clear.Click+=(_,_)=>_archive.Clear();reuse.Controls.Add(clear);
        var existing=Action("Use an installed client");existing.Width=220;existing.Click+=async(_,_)=>await UseExisting();reuse.Controls.Add(existing);layout.Controls.Add(reuse,0,6);
        layout.Controls.Add(new Label{Text="The installer verifies files and prepares AsgardAge automatically. Existing game folders and imported archives are preserved.",AutoSize=false,Dock=DockStyle.Fill,ForeColor=Color.FromArgb(151,178,181)},0,7);
        layout.Controls.Add(_status,0,8);layout.Controls.Add(_progress,0,9);
        var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};_install.Enabled=false;_install.Width=220;_install.Click+=async(_,_)=>await Install();actions.Controls.Add(_install);_cancel.Click+=(_,_)=>{if(_running){_lifetime.Cancel();_cancel.Enabled=false;}else Close();};actions.Controls.Add(_cancel);layout.Controls.Add(actions,0,10);
        Controls.Add(layout);UiText.Attach(this);
        Shown+=async(_,_)=>{if(!preview)await LoadCatalog();};
        FormClosing+=(_,e)=>{if(_running){e.Cancel=true;_lifetime.Cancel();_cancel.Enabled=false;}};
        FormClosed+=(_,_)=>{_lifetime.Cancel();_lifetime.Dispose();_updates.Dispose();};
    }
    internal void RenderPreview(string file,string language)
    {
        UiText.SetLanguage(language);UiText.Attach(this);
        _description.Text=UiText.T("Verified AsgardAge client installation")+" · 0.9.0\n"+
            string.Format(UiText.T("Download: {0:F1} GiB · Installed game: {1:F1} GiB"),22.1,64.5)+"\n"+
            UiText.T("Keep about 100 GiB free when downloading, or 75 GiB when importing the supported archive.");
        _status.Text=UiText.T("Choose your folder, then install. Interrupted downloads can be resumed.");_install.Enabled=true;
        StartPosition=FormStartPosition.Manual;Location=new(-20000,-20000);ShowInTaskbar=false;Show();Application.DoEvents();
        using var bitmap=new Bitmap(Width,Height);DrawToBitmap(bitmap,new(0,0,Width,Height));bitmap.Save(file);Close();
    }
    private static Button Action(string text,bool primary=false)=>new(){Text=text,Width=135,Height=34,FlatStyle=FlatStyle.Flat,BackColor=primary?Color.FromArgb(222,191,131):Color.FromArgb(21,45,52),ForeColor=primary?Color.FromArgb(12,27,34):Color.White,Margin=new(0,0,10,0)};
    private async Task LoadCatalog()
    {
        try
        {
            _catalog=ClientInstallProtocol.Verify(await _updates.Document("channels/test/client-install.json",_lifetime.Token),DateTimeOffset.UtcNow);
            if(IsDisposed)return;
            _description.Text=UiText.T("Verified AsgardAge client installation")+" · "+_catalog.Version+"\n"+
                string.Format(UiText.T("Download: {0:F1} GiB · Installed game: {1:F1} GiB"),_catalog.Archive.Size/1073741824d,_catalog.UnpackedBytes/1073741824d)+"\n"+UiText.T("Keep about 100 GiB free when downloading, or 75 GiB when importing the supported archive.");
            _install.Enabled=true;_status.Text=UiText.T("Choose your folder, then install. Interrupted downloads can be resumed.");
        }
        catch(Exception ex){if(!IsDisposed){_description.Text=UiText.T("Client installation is currently unavailable.");_status.Text=ex.Message;}}
    }
    private async Task UseExisting()
    {
        if(_running)return;
        using var f=new OpenFileDialog{Filter="ArcheAge 10.x|archeage.exe",CheckFileExists=true};if(f.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            if(_catalog is null)throw new IOException("Load the signed installation catalog before selecting a client.");
            if(!string.Equals(await ClientInstaller.FileHash(f.FileName,_lifetime.Token),_catalog.ExecutableSha256,StringComparison.OrdinalIgnoreCase))throw new IOException("This is not the supported 64-bit client executable.");
            GamePath=Path.GetFullPath(f.FileName);DialogResult=DialogResult.OK;Close();
        }
        catch(Exception ex){_status.Text=ex.Message;}
    }
    private async Task Install()
    {
        if(_running||_catalog is null)return;_running=true;_install.Enabled=false;
        foreach(var control in Controls[0].Controls.Cast<Control>().Where(c=>c is FlowLayoutPanel).SelectMany(c=>c.Controls.Cast<Control>()))if(control!=_cancel)control.Enabled=false;
        _cancel.Text=UiText.T("Pause installation");
        try
        {
            var progress=new Progress<InstallProgress>(p=>
            {
                if(IsDisposed)return;_status.Text=UiText.T(p.Phase)+(p.Total>0?$" · {p.Current/1073741824d:F2} / {p.Total/1073741824d:F2} GiB":"");
                _progress.Style=p.Total>0?ProgressBarStyle.Continuous:ProgressBarStyle.Marquee;
                if(p.Total>0)_progress.Value=(int)Math.Clamp(p.Current*100d/p.Total,0,100);
            });
            GamePath=await new ClientInstaller(_updates).Install(_catalog,_destination.Text,string.IsNullOrWhiteSpace(_archive.Text)?null:_archive.Text,progress,_lifetime.Token);
            _running=false;DialogResult=DialogResult.OK;Close();
        }
        catch(OperationCanceledException){_status.Text=UiText.T("Installation paused. Reopen this folder to resume; existing game files are unchanged.");}
        catch(Exception ex){_status.Text=ex.Message;}
        finally
        {
            if(!IsDisposed){_running=false;_progress.Style=ProgressBarStyle.Continuous;_cancel.Text=UiText.T("Close");_cancel.Enabled=true;}
        }
    }
}
