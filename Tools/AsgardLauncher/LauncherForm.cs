using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using AAEmu.Login.Core.Services;
using Asgard.Companion;

namespace AsgardLauncher;

internal sealed record Challenge(string Nonce, string Salt, int Rounds);

internal sealed class LauncherForm : Form
{
    private static readonly Color Ink = Color.FromArgb(12, 27, 34), PanelColor = Color.FromArgb(21, 45, 52),
        Gold = Color.FromArgb(222, 191, 131), Muted = Color.FromArgb(151, 178, 181), Paper = Color.FromArgb(233, 239, 230);
    private readonly CompanionClient _api = new();
    private readonly bool _preview;
    private CompanionSettings _settings;
    private CompanionSession? _session;
    private CompanionOverview? _overview;
    private DateTime _overviewAt = DateTime.MinValue;
    private readonly Image _art;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 5000 };
    private readonly NotifyIcon _tray = new() { Icon = SystemIcons.Application, Text = "Asgard Companion" };
    private readonly TextBox _user = new(), _password = new() { UseSystemPasswordChar = true },_factor=new(){UseSystemPasswordChar=true,MaxLength=40};
    private readonly CheckBox _remember = new() { Text = "Remember password on this PC", AutoSize = true };
    private Label _status = new();
    private Panel _body = new();
    private Button _start = new();
    private string _page = "overview";
    private DataGridView? _grid;
    private Label? _pagination;
    private int _generation;
    private bool _refreshing, _signingIn;
    private MapPane? _mapPane;
    private AuctionPane? _auctionPane;
    private ProjectPane? _projectPane;
    private JournalPane? _journal;
    private CharactersPane? _charactersPane;
    private SecurityPane? _securityPane;
    private bool _journalLoaded;
    private Label[] _overviewValues=[];
    private Label? _wallet;
    private readonly List<ComboBox> _languagePickers=[];
    private bool _changingLanguage;
    private readonly CancellationTokenSource _updateLifetime=new();
    private UpdateClient? _updates;
    private bool _checkingUpdates;
    private readonly Dictionary<string, Button> _navigation = new();

    public LauncherForm(bool preview = false)
    {
        _preview = preview;
        _settings = preview ? new("Preview", false, CompanionSettings.DefaultGame) : CompanionSettings.Load();
        UiText.SetLanguage(_settings.Language);UiText.Attach(this);
        using var stream = typeof(LauncherForm).Assembly.GetManifestResourceStream("AsgardLauncher.Assets.asgard-coast.png")!;
        using var source = Image.FromStream(stream);_art = new Bitmap(source);
        Text = "Asgard Companion · ArcheAge";ClientSize = new Size(1280, 800);MinimumSize = new Size(1060, 720);
        DoubleBuffered=true;
        StartPosition = FormStartPosition.CenterScreen;BackColor = Ink;ForeColor = Paper;Font = new Font("Segoe UI", 10);
        _tray.DoubleClick += (_, _) => { Show();WindowState = FormWindowState.Normal;Activate();_tray.Visible = false; };
        _timer.Tick += async (_, _) => { if (_session is not null && Visible && !_preview) await Run(() => RefreshPage()); };
        FormClosed += (_, _) => { _updateLifetime.Cancel();_updates?.Dispose();_updateLifetime.Dispose();_timer.Dispose();_tray.Dispose();_api.Dispose();_art.Dispose(); };
        Shown+=async(_,_)=>{if(!_preview){if(!File.Exists(_settings.GamePath))InstallClient();await CheckForUpdates(false);}};
        ShowLogin();
    }
    private static Label Label(string text, float size = 10, Color? color = null) => new()
    { Text = text, AutoSize = true, ForeColor = color ?? Paper, Font = new Font("Segoe UI", size), Margin = new Padding(0, 0, 0, 12) };
    private static Button Button(string text, bool primary = false) => new()
    { Text = text, UseMnemonic = false, AutoSize = false, Size = new Size(160, 40), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
        BackColor = primary ? Gold : PanelColor, ForeColor = primary ? Ink : Paper, Font = new Font("Segoe UI", 10, FontStyle.Bold), Margin = new Padding(0, 0, 12, 0) };
    private static void Style(TextBox field)
    { field.BackColor = Color.FromArgb(229, 234, 224);field.ForeColor = Ink;field.BorderStyle = BorderStyle.FixedSingle;field.Font = new Font("Segoe UI", 12);field.Dock = DockStyle.Fill; }
    private static void Clear(Control control) { foreach (Control child in control.Controls.Cast<Control>().ToArray()) child.Dispose();control.Controls.Clear(); }
    private ComboBox LanguagePicker()
    {
        var picker=new ComboBox {Width=125,DropDownStyle=ComboBoxStyle.DropDownList,Margin=new Padding(0,4,12,0)};
        picker.Items.AddRange(new[]{"English","Deutsch"});picker.SelectedIndex=UiText.Language=="de"?1:0;_languagePickers.Add(picker);
        picker.Disposed+=(_,_)=>_languagePickers.Remove(picker);
        picker.SelectedIndexChanged+=async(_,_)=>
        {
            if(_changingLanguage||_preview)return;
            await Run(async()=>
            {
                _changingLanguage=true;
                try
                {
                    _settings=_settings with{Language=picker.SelectedIndex==1?"de":"en"};_settings.Save();
                    _generation++;UiText.SetLanguage(_settings.Language);
                    foreach(var other in _languagePickers.ToArray())if(!other.IsDisposed)other.SelectedIndex=UiText.Language=="de"?1:0;
                    _overviewAt=DateTime.MinValue;_projectPane?.ReloadLanguage();_mapPane?.ReloadLanguage();_auctionPane?.ReloadLanguage();_charactersPane?.ReloadLanguage();
                    if(_session is not null)
                    {
                        if(_journal is not null&&_page=="items")await _journal.ReloadLanguage();
                        else await RefreshPage();
                    }
                }
                finally{_changingLanguage=false;}
            });
        };
        return picker;
    }
    private void ShowLogin()
    {
        _timer.Stop();_generation++;_session = null;_overview = null;_overviewAt = DateTime.MinValue;
        // Login controls are retained between sessions, so detach them before disposing the previous view.
        _user.Parent?.Controls.Remove(_user);_password.Parent?.Controls.Remove(_password);_factor.Parent?.Controls.Remove(_factor);_remember.Parent?.Controls.Remove(_remember);
        Clear(this);BackgroundImage = _art;BackgroundImageLayout = ImageLayout.Zoom;
        var panel = new SmoothPanel { Dock = DockStyle.Right, Width = 440, BackColor = Ink, Padding = new Padding(38, 50, 38, 25),AutoScroll=true };
        var layout = new SmoothTable { Dock = DockStyle.Top, AutoSize=true, ColumnCount = 1, RowCount = 15 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        // Captions must retain their preferred text height after translation and DPI/font scaling.
        // Fixed rows previously subtracted the shared label margin from the available text area.
        for(var row=0;row<layout.RowCount;row++)layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var heading = Label("A S G A R D", 28, Gold);heading.Font = new Font("Georgia", 28, FontStyle.Bold);
        layout.Controls.Add(heading, 0, 0);layout.Controls.Add(Label("Your world, within reach.\nCOMPANION · ARCHEAGE 10.x", 11, Muted), 0, 1);
        layout.Controls.Add(Label("GAME ACCOUNT", 10, Gold), 0, 2);Style(_user);_user.Text = _settings.Username;layout.Controls.Add(_user, 0, 3);
        layout.Controls.Add(Label("PASSWORD", 10, Gold), 0, 4);Style(_password);layout.Controls.Add(_password, 0, 5);
        layout.Controls.Add(Label("AUTHENTICATOR / RECOVERY CODE (OPTIONAL)",9,Gold),0,6);Style(_factor);_factor.Clear();layout.Controls.Add(_factor,0,7);
        _remember.ForeColor = Muted;_remember.Checked = _settings.RememberPassword;layout.Controls.Add(_remember, 0, 8);
        var signIn = Button("SIGN IN", true);signIn.Dock = DockStyle.Fill;signIn.Margin = new Padding(0, 0, 0, 10);layout.Controls.Add(signIn, 0, 9);
        _status = Label("Sign in to browse your characters and current auctions.", 10, Muted);_status.Anchor=AnchorStyles.Left|AnchorStyles.Right;layout.Controls.Add(_status, 0, 10);
        layout.Controls.Add(Label("PRIVATE PVE COMMUNITY", 9, Gold), 0, 11);
        var register=Button("CREATE ACCOUNT");register.Dock=DockStyle.Fill;
        register.Click+=(_,_)=>
        {
            if(_signingIn||_preview)return;
            using var registration=new RegistrationForm(_api,_art);
            if(registration.ShowDialog(this)!=DialogResult.OK)return;
            _user.Text=registration.RegisteredUsername;_password.Clear();
            _status.Text=UiText.T("Email verified. Your account is ready. Sign in to play.");
        };
        layout.Controls.Add(register,0,12);
        var options=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,WrapContents=true,Margin=new Padding(0,4,0,10)};options.Controls.Add(LanguagePicker());
        var checkUpdates=Button("Check for updates");checkUpdates.Width=190;checkUpdates.Height=32;checkUpdates.Click+=async(_,_)=>await CheckForUpdates(true);options.Controls.Add(checkUpdates);layout.Controls.Add(options,0,13);
        var install=Button("Install game client");install.Dock=DockStyle.Fill;install.Click+=(_,_)=>InstallClient();layout.Controls.Add(install,0,14);
        for(var row=0;row<layout.RowCount;row++)
        {
            var control=layout.GetControlFromPosition(0,row)!;
            if(control is Label caption)
            {
                caption.Anchor=AnchorStyles.Left|AnchorStyles.Right;
                caption.Margin=new Padding(0,row is 2 or 4 or 6 or 11?8:0,0,row is 2 or 4 or 6?6:12);
            }
            else if(control is TextBox)control.Margin=new Padding(0,0,0,6);
        }
        panel.Controls.Add(layout);Controls.Add(panel);AcceptButton = signIn;
        _password.Clear();
        if (!_preview && _settings.RememberPassword && _settings.Username.Length > 0)
        { try { _password.Text = CredentialVault.Load(_settings.Username) ?? ""; } catch (Exception ex) { _status.Text = "Password storage unavailable: " + ex.Message; } }
        signIn.Click += async (_, _) =>
        {
            if (_signingIn || _preview) return;_signingIn = true;signIn.Enabled = false;
            await Run(async () =>
            {
                var user = _user.Text.Trim();var password = _password.Text;
                if (user.Length is < 1 or > 32 || user.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_') || password.Length is < 1 or > 256)
                    throw new InvalidOperationException("Enter a valid game account and password.");
                _status.Text = "Signing in …";
                var session = await _api.Login(user, password,_factor.Text.Trim());
                try
                {
                    if (_settings.Username.Length > 0 && !string.Equals(_settings.Username, user, StringComparison.OrdinalIgnoreCase)) CredentialVault.Forget(_settings.Username);
                    if (_remember.Checked) CredentialVault.Save(user, password);else CredentialVault.Forget(user);
                    _settings = _settings with {Username=user,RememberPassword=_remember.Checked};_settings.Save();
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
                { MessageBox.Show(this, UiText.F($"Signed in. Could not save settings: {ex.Message}"), "Asgard Companion"); }
                _password.Clear();_factor.Clear();_session = session;ShowCompanion();await RefreshPage();
            });
            _signingIn = false;if (!signIn.IsDisposed) signIn.Enabled = true;
        };
    }
    private void ShowCompanion()
    {
        _user.Parent?.Controls.Remove(_user);_password.Parent?.Controls.Remove(_password);_factor.Parent?.Controls.Remove(_factor);_remember.Parent?.Controls.Remove(_remember);
        Clear(this);BackgroundImage = null;AcceptButton = null;
        var root = new SmoothTable { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Margin = Padding.Empty, Padding = Padding.Empty };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 212));root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 85));root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));root.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        var nav = new SmoothPanel { Dock = DockStyle.Fill, BackColor = PanelColor, Padding = new Padding(20, 28, 20, 15), Margin = Padding.Empty };
        root.Controls.Add(nav, 0, 0);root.SetRowSpan(nav, 3);
        var navLayout = new SmoothFlow { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        navLayout.Controls.Add(Label("A S G A R D", 18, Gold));navLayout.Controls.Add(Label("COMPANION", 9, Muted));
        _navigation.Clear();
        foreach (var (key, text) in new[] { ("overview", "Overview"), ("characters", "My characters"), ("auctions", "Auction house"), ("items", "Items & recipes"), ("map", "Map & travel"), ("project", "Project monitor"), ("security","Account security"), ("settings", "Settings") })
        { var b = Button(text);b.Width = 172;b.Height = 45;b.Margin = new Padding(0, 12, 0, 0);b.TextAlign = ContentAlignment.MiddleLeft;b.FlatAppearance.BorderSize = 0;b.Click += async (_, _) => await Run(async () => { Navigate(key);await RefreshPage(); });navLayout.Controls.Add(b);_navigation[key] = b; }
        var tray = Button("Minimize to tray");tray.Width = 172;tray.Margin = new Padding(0, 55, 0, 0);tray.Click += (_, _) => { _tray.Visible = true;Hide(); };navLayout.Controls.Add(tray);nav.Controls.Add(navLayout);
        var header = new SmoothTable { Dock = DockStyle.Fill, ColumnCount = 4, Padding = new Padding(24, 20, 18, 12), Margin = Padding.Empty };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,140));header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 172));header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
        header.Controls.Add(Label($"Welcome, {_session!.Username}", 16, Gold), 0, 0);
        header.Controls.Add(LanguagePicker(),1,0);
        _start = Button("START GAME", true);header.Controls.Add(_start, 2, 0);_start.Click += async (_, _) => await Run(StartGame);
        var logout = Button("Sign out");logout.Width = 104;header.Controls.Add(logout, 3, 0);logout.Click += async (_, _) =>
        { logout.Enabled = false;try { await _api.Logout(); } catch { }if (!IsDisposed) ShowLogin(); };
        root.Controls.Add(header, 1, 0);
        _body = new SmoothPanel { Dock = DockStyle.Fill, Padding = new Padding(24, 0, 24, 12), Margin = Padding.Empty };root.Controls.Add(_body, 1, 1);
        _status = Label("Connected · Live updates every 5 seconds", 9, Muted);_status.Dock = DockStyle.Fill;_status.AutoSize = false;_status.Padding = new Padding(24, 8, 0, 0);root.Controls.Add(_status, 1, 2);
        Controls.Add(root);Navigate("overview");if (!_preview) _timer.Start();
    }
    private void Navigate(string page)
    {
        _generation++;_page=page;_grid=null;_pagination=null;
        _status.Text="Connected · Live updates every 5 seconds";
        Clear(_body);_mapPane=null;_auctionPane=null;_projectPane=null;_journal=null;_charactersPane=null;_securityPane=null;_journalLoaded=false;
        _body.Padding=page=="map"?new Padding(12,0,12,4):new Padding(24,0,24,12);
        foreach(var (key,button) in _navigation){button.BackColor=key==page?Gold:PanelColor;button.ForeColor=key==page?Ink:Paper;}
        if(page=="overview"){ShowOverview();return;}
        if(page=="settings"){ShowSettings();return;}
        void Error(Exception ex){if(ex is UnauthorizedAccessException)ShowLogin();if(!IsDisposed)_status.Text=ex.Message;}
        if(page=="security")
        {
            _securityPane=new SecurityPane(_api,Error,password=>
            {if(_settings.RememberPassword)CredentialVault.Save(_settings.Username,password);});
            _body.Controls.Add(_securityPane);_ = Run(()=>_securityPane.LoadOnce());return;
        }
        if(page=="auctions"){_auctionPane=new AuctionPane(_api,Error,_preview);_body.Controls.Add(_auctionPane);return;}
        if(page=="map"){_mapPane=new MapPane(_api,Error);_body.Controls.Add(_mapPane);return;}
        if(page=="items"){_journal=new JournalPane(_api,Error,_preview);_body.Controls.Add(_journal);return;}
        if(page=="project"){_projectPane=new ProjectPane(_api);_body.Controls.Add(_projectPane);return;}
        if(page=="characters")
        {
            _charactersPane=new CharactersPane(_api,Error,id=>_ = Run(async()=>
            {
                Navigate("items");var journal=_journal!;await journal.LoadItems();
                if(journal.IsDisposed)return;_journalLoaded=true;await journal.OpenItem(id);
            }),_session?.Username??"",_preview);
            _body.Controls.Add(_charactersPane);if(_overview is not null)_charactersPane.Display(_overview.Characters);return;
        }
        var layout=new SmoothTable{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=Padding.Empty};
        layout.ColumnStyles.Add(new(SizeType.Percent,100));layout.RowStyles.Add(new(SizeType.Absolute,68));layout.RowStyles.Add(new(SizeType.Percent,100));layout.RowStyles.Add(new(SizeType.Absolute,36));
        layout.Controls.Add(Label("My characters\nYour characters · Saved values when offline, live when online",13,Gold),0,0);
        _grid=Grid();layout.Controls.Add(_grid,0,1);_pagination=Label("Loading …",10,Muted);layout.Controls.Add(_pagination,0,2);_body.Controls.Add(layout);
        Columns("Name","Level","Race","Skillsets","Gold","Bank","Status");
    }
    private static DataGridView Grid()
    {
        var g = new SmoothGrid { Dock = DockStyle.Fill, BackgroundColor = Ink, BorderStyle = BorderStyle.None, ReadOnly = true,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false, MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            EnableHeadersVisualStyles = false, GridColor = PanelColor, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            ColumnHeadersHeight = 42, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing };
        g.DefaultCellStyle = new DataGridViewCellStyle { BackColor = Ink, ForeColor = Paper, SelectionBackColor = Color.FromArgb(44, 75, 79), SelectionForeColor = Color.White, Font = new Font("Segoe UI", 10), Padding = new Padding(6, 0, 0, 0) };
        g.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(15, 33, 40);g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = PanelColor, ForeColor = Gold, Font = new Font("Segoe UI", 9, FontStyle.Bold), Padding = new Padding(5) };g.RowTemplate.Height = 38;return g;
    }
    private void Columns(params string[] names)
    { foreach (var name in names) { var index = _grid!.Columns.Add(name, name);var c = _grid.Columns[index];c.SortMode = DataGridViewColumnSortMode.NotSortable;c.FillWeight = name is "Item" or "Skillsets" ? 220 : name is "Quantity" or "Level" or "ID" ? 55 : 100; } }
    private void Rows(IEnumerable<(object Id, object[] Values, string Detail)> entries)
    {
        if (_grid is null) return;
        var rows=entries.ToArray();var selected=_grid.CurrentRow?.Tag;var scroll=_grid.FirstDisplayedScrollingRowIndex;
        var same=_grid.Rows.Count==rows.Length && rows.Select((r,i)=>Equals(r.Id,_grid.Rows[i].Tag)).All(x=>x);
        var smooth=_grid as SmoothGrid;smooth?.BeginUpdate();
        try
        {
            if(!same)_grid.Rows.Clear();
            DataGridViewRow? restored=null;
            for(var i=0;i<rows.Length;i++)
            {
                var row=rows[i];if(!same)_grid.Rows.Add(row.Values);
                var target=_grid.Rows[i];target.Tag=row.Id;
                for(var j=0;j<row.Values.Length;j++){if(!Equals(target.Cells[j].Value,row.Values[j]))target.Cells[j].Value=row.Values[j];if(target.Cells[j].ToolTipText!=row.Detail)target.Cells[j].ToolTipText=row.Detail;}
                if(Equals(selected,row.Id))restored=target;
            }
            if(!same)
            {
                if(restored is not null)_grid.CurrentCell=restored.Cells[0];
                else if(selected is not null){_grid.CurrentCell=null;_grid.ClearSelection();}
                if(scroll>=0&&scroll<_grid.Rows.Count)_grid.FirstDisplayedScrollingRowIndex=scroll;
            }
        }
        finally{smooth?.EndUpdate();}
    }
    private void ShowOverview()
    {
        var layout=new SmoothTable{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4};
        layout.RowStyles.Add(new(SizeType.Absolute,255));layout.RowStyles.Add(new(SizeType.Absolute,100));layout.RowStyles.Add(new(SizeType.Absolute,115));layout.RowStyles.Add(new(SizeType.Percent,100));
        var hero=new CoastBanner(_art,"Your adventure awaits"){Dock=DockStyle.Fill,Margin=new Padding(0,0,0,20)};
        layout.Controls.Add(hero,0,0);
        var stats=new SmoothTable{Dock=DockStyle.Fill,ColumnCount=3};_overviewValues=new Label[3];
        var captions=new[]{"CHARACTERS","AUCTION LISTINGS","PLAYERS ONLINE"};
        for(var i=0;i<3;i++)
        {
            stats.ColumnStyles.Add(new(SizeType.Percent,33.33f));
            var panel=new SmoothPanel{Dock=DockStyle.Fill,BackColor=PanelColor,Margin=new Padding(0,0,12,12),Padding=new Padding(16)};
            var value=Label("…",24,Gold);value.Dock=DockStyle.Top;_overviewValues[i]=value;
            var caption=Label(captions[i],9,Muted);caption.Dock=DockStyle.Bottom;panel.Controls.Add(value);panel.Controls.Add(caption);stats.Controls.Add(panel);
        }
        layout.Controls.Add(stats,0,1);
        _wallet=Label("Loading your account …",12);_wallet.Padding=new Padding(4,12,0,0);layout.Controls.Add(_wallet,0,2);
        var shortcuts=new SmoothFlow{Dock=DockStyle.Fill,Padding=new Padding(0,12,0,0)};
        foreach(var (key,text) in new[]{("auctions","Explore auctions"),("characters","My characters"),("items","Items & recipes")})
        {var button=Button(text,key=="auctions");button.Width=205;button.Click+=async(_,_)=>await Run(async()=>{Navigate(key);await RefreshPage();});shortcuts.Controls.Add(button);}
        layout.Controls.Add(shortcuts,0,3);_body.Controls.Add(layout);UpdateOverview();
    }
    private void UpdateOverview()
    {
        if(_overview is null||_overviewValues.Length!=3||_wallet is null)return;
        var values=new[]{_overview.Characters.Length.ToString(),_overview.AuctionCount.ToString("N0"),_overview.OnlinePlayers.ToString()};
        for(var i=0;i<3;i++)if(_overviewValues[i].Text!=values[i])_overviewValues[i].Text=values[i];
        var text=$"YOUR ACCOUNT\nLoyalty  {_overview.Loyalty:N0}     Credits  {_overview.Credits:N0}\nLabor  {_overview.Labor:N0}     Online labor  {_overview.LocalLabor:N0}";
        if(_wallet.Text!=text)_wallet.Text=text;
    }
    private void ShowSettings()
    {
        var layout = new SmoothFlow { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        layout.Controls.Add(Label("Launcher language",14,Gold));layout.Controls.Add(LanguagePicker());
        layout.Controls.Add(Label("Game language",14,Gold));
        var gameLanguage=new ComboBox {Width=220,DropDownStyle=ComboBoxStyle.DropDownList};gameLanguage.Items.AddRange(new[]{"English","Deutsch"});gameLanguage.SelectedIndex=_settings.GameLanguage=="de"?1:0;
        gameLanguage.SelectedIndexChanged+=async(_,_)=>await Run(()=>{_settings=_settings with{GameLanguage=gameLanguage.SelectedIndex==1?"de":"en"};_settings.Save();_status.Text="Game language saved. It will apply at the next game start.";return Task.CompletedTask;});layout.Controls.Add(gameLanguage);
        layout.Controls.Add(Label("Settings", 24, Gold));layout.Controls.Add(Label("ArcheAge-Client", 12));
        var path = new TextBox { Text = _settings.GamePath, Width = 720 };Style(path);path.Dock = DockStyle.None;layout.Controls.Add(path);
        var browse = Button("Choose client");browse.Click += (_, _) => { using var dialog = new OpenFileDialog { Filter = "ArcheAge|archeage.exe", CheckFileExists = true };if (dialog.ShowDialog(this) == DialogResult.OK) path.Text = dialog.FileName; };layout.Controls.Add(browse);
        var save = Button("Save path", true);save.Margin = new Padding(0, 15, 0, 25);save.Click += async (_, _) => await Run(() => { ValidateGame(path.Text);_settings = _settings with { GamePath = Path.GetFullPath(path.Text) };_settings.Save();_status.Text = "Client path saved.";return Task.CompletedTask; });layout.Controls.Add(save);
        layout.Controls.Add(Label("Saved password", 14, Gold));layout.Controls.Add(Label(_settings.RememberPassword ? "Your password is stored in Windows Credential Manager." : "No password is saved for this account.", 10, Muted));
        var forget = Button("Forget password");forget.Width = 235;forget.Enabled = _settings.RememberPassword;
        forget.Click += async (_, _) => await Run(() => { CredentialVault.Forget(_settings.Username);_settings = _settings with { RememberPassword = false };_settings.Save();forget.Enabled = false;_status.Text = "Saved password removed.";return Task.CompletedTask; });layout.Controls.Add(forget);
        var checkUpdates=Button("Check for updates");checkUpdates.Width=235;checkUpdates.Click+=async(_,_)=>await CheckForUpdates(true);layout.Controls.Add(checkUpdates);
        var install=Button("Install game client");install.Width=235;install.Click+=(_,_)=>InstallClient();layout.Controls.Add(install);
        var details = Label($"Asgard Companion {typeof(Program).Assembly.GetName().Version!.ToString(3)}\nServer: {ServerProfile.Current.Endpoint.Host}\nLive data: checked every 5 seconds\nSession expires {_session!.ExpiresAt.ToLocalTime():dd.MM.yyyy HH:mm}", 10, Muted);details.Margin = new Padding(0, 35, 0, 0);layout.Controls.Add(details);_body.Controls.Add(layout);
    }
    private void InstallClient()
    {
        if(_preview)return;
        using var dialog=new ClientInstallDialog();
        if(dialog.ShowDialog(this)!=DialogResult.OK||dialog.GamePath is null)return;
        _settings=_settings with{GamePath=dialog.GamePath};_settings.Save();_status.Text=UiText.T("Client ready. You can sign in and start the game.");
    }
    private async Task CheckForUpdates(bool manual)
    {
        if(_checkingUpdates||_preview)return;_checkingUpdates=true;
        try
        {
            _updates??=new UpdateClient();var catalog=await _updates.Check(_updateLifetime.Token);if(IsDisposed)return;
            var launcher=typeof(Program).Assembly.GetName().Version!;var client=UpdateClient.InstalledClient(_settings.GamePath);
            var available=catalog.Components.Any(c=>c.Id=="launcher"?UpdateProtocol.Version(c.Version)>launcher:
                client is not null&&UpdateProtocol.Version(c.Version)>UpdateProtocol.Version(client));
            if(!manual&&(!available||MessageBox.Show(this,UiText.T("A verified update is available. Open update details?"),UiText.T("AsgardAge updates"),MessageBoxButtons.YesNo,MessageBoxIcon.Information)!=DialogResult.Yes))return;
            using var dialog=new UpdateDialog(_updates,catalog,_settings.GamePath);dialog.ShowDialog(this);
        }
        catch(OperationCanceledException) when(_updateLifetime.IsCancellationRequested){}
        catch(Exception ex){if(manual&&!IsDisposed)MessageBox.Show(this,UiText.T("Updates could not be checked. Your current installation is unchanged.")+"\n\n"+ex.Message,UiText.T("AsgardAge updates"),MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        finally{_checkingUpdates=false;}
    }
    private async Task RefreshPage()
    {
        if (_preview || _session is null) return;
        if (_page == "auctions" && _auctionPane is not null) { await _auctionPane.RefreshLive();return; }
        if (_page == "map" && _mapPane is not null) { await _mapPane.RefreshLive();return; }
        if (_refreshing) return;_refreshing = true;var generation = _generation;var page = _page;
        try
        {
            if (DateTime.UtcNow - _overviewAt > TimeSpan.FromSeconds(30)) { var overview = await _api.Overview();if (generation != _generation) return;_overview = overview;_overviewAt = DateTime.UtcNow; }
            if (generation != _generation) return;
            if (page == "overview") UpdateOverview();
            else if (page == "characters")
            {if(_charactersPane is {} characters){characters.Display(_overview!.Characters);await characters.RefreshLive();if(generation!=_generation)return;}}
            else if (page == "items" && _journal is not null && !_journalLoaded)
            {var journal=_journal;await journal.LoadItems();if(generation!=_generation)return;_journalLoaded=true;}
            else if (page == "map" && _mapPane is not null) await _mapPane.RefreshLive();
            else if (page == "project" && _projectPane is not null) await _projectPane.RefreshLive();
            _status.Text = $"Connected · Last checked {DateTime.Now:HH:mm:ss} · {_overview?.LoadedZones}/{_overview?.AvailableZones} world zones loaded";
        }
        finally { _refreshing = false; }
    }
    internal static string Money(long copper) => copper <= 0 ? "—" : $"{copper / 10000:N0}g {copper / 100 % 100:00}s {copper % 100:00}c";
    private static void ValidateGame(string path)
    { if (!File.Exists(path) || !string.Equals(Path.GetFileName(path), "archeage.exe", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Choose the 10.x archeage.exe client in Settings."); }
    private async Task StartGame()
    {
        if (_preview) return;if(!File.Exists(_settings.GamePath))InstallClient();ValidateGame(_settings.GamePath);
        if (Process.GetProcessesByName("archeage").Any()) throw new InvalidOperationException("ArcheAge is already running. The companion stays open.");
        ClientLocale.Apply(_settings.GameLanguage=="de"?"de":"en");
        _start.Enabled = false;
        try
        {
            var launch = await _api.Launch();var start = new ProcessStartInfo(_settings.GamePath) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(_settings.GamePath)! };
            foreach (var argument in new[] { "-t", "-strUserToken=" + launch.Token, "-StrUserName=" + launch.Username, "-PASSPORTSVRIP=" + launch.Host, "-sIp=" + launch.Host, "-sPort=" + launch.Port, "-serverId=" + launch.ServerId, "-selectedServerId=" + launch.ServerId }) start.ArgumentList.Add(argument);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start the game.");
            _status.Text = "ArcheAge started. Your companion stays open.";
        }
        finally { _start.Enabled = true; }
    }
    private async Task Run(Func<Task> action)
    {
        try { await action(); }
        catch (UnauthorizedAccessException ex) { if (_session is not null) ShowLogin();_status.Text = ex.Message; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
        { if (!IsDisposed) _status.Text = ex.Message; }
    }
    internal static string CreateToken(string username, string password, Challenge challenge)
    {
        var key = new byte[32];
        try { Sha256Crypt.ComputeRaw(password, challenge.Salt, challenge.Rounds, key);var message = Encoding.UTF8.GetBytes("asgard-launch-v1\n" + username + "\n" + challenge.Nonce);var proof = HMACSHA256.HashData(key, message);return challenge.Nonce + "." + Convert.ToBase64String(proof).TrimEnd('=').Replace('+', '-').Replace('/', '_'); }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
    internal void RenderPreview(string path, string page, string? dataFile=null, string? mapsDirectory=null,string language="en",int width=1280,int height=800,string mapKey="z9")
    {
        if (!_preview) throw new InvalidOperationException();
        ClientSize=new Size(width,height);
        _settings=_settings with{Language=language};UiText.SetLanguage(language);
        if(page=="login")ShowLogin();
        using var previewImage=page=="map" && mapsDirectory is not null ? Image.FromFile(Path.Combine(mapsDirectory,mapKey+".png")) : null;
        if (page != "login")
        {
            _session = new("preview-only", "AsgardAdmin", DateTimeOffset.Now.AddHours(8));
            _overview = new("AsgardAdmin", 2, 5, 133, 2000, 1980, 0, 1250, 500, [new(1001, "Testme", 55, "Ferre", "Battlerage / Defense / Vitalism", 12345678, 25000000, false, 0)]);
            ShowCompanion();Navigate(page);
            if(page=="map" && dataFile is not null && previewImage is not null)
            {
                using var data=System.Text.Json.JsonDocument.Parse(File.ReadAllText(dataFile));
                var atlas=System.Text.Json.JsonSerializer.Deserialize<CompanionAtlas>(data.RootElement.GetProperty("Atlas").GetRawText())!;
                _mapPane!.Preview(atlas,previewImage,mapKey);
                if(data.RootElement.TryGetProperty("Resources",out var resourceData))_mapPane.PreviewResources(System.Text.Json.JsonSerializer.Deserialize<CompanionResourceCatalog>(resourceData.GetRawText())!);
            }
            if(page=="project" && dataFile is not null)
                _projectPane!.Display(CompanionProjectPresentation.Display(System.Text.Json.JsonSerializer.Deserialize<CompanionProject>(File.ReadAllText(dataFile))!,language));
            if(page=="items" && dataFile is not null)
            {
                using var data=System.Text.Json.JsonDocument.Parse(File.ReadAllText(dataFile));
                _journal!.Display(System.Text.Json.JsonSerializer.Deserialize<CompanionPage<CompanionItem>>(data.RootElement.GetProperty("Page").GetRawText())!);
                _journal.PreviewDetail(System.Text.Json.JsonSerializer.Deserialize<CompanionItemDetail>(data.RootElement.GetProperty("Detail").GetRawText())!,mapsDirectory);
            }
            if(page=="overview")
            {
                var existing=_body.Controls[0];for(var i=0;i<20;i++)UpdateOverview();
                if(!ReferenceEquals(existing,_body.Controls[0])||existing.IsDisposed)throw new InvalidOperationException("Overview recreated on refresh");
            }
            if (page == "auctions") _auctionPane!.SetPreview(new(Enumerable.Range(1, 15).Select(i => new CompanionAuction((ulong)i, (uint)(1000+i), new[] { "Lumber", "Stone Brick", "Iron Ingot", "Scroll: Farm Freighter", "Stormwraith Kirin" }[(i-1)%5], i%8, 15, "Materials", 100, 15000, 0, 35000, "AsgardMarket", true, DateTimeOffset.Now.AddMinutes(-i), DateTimeOffset.Now.AddHours(20))).ToArray(), 2000, 1, 100, DateTimeOffset.Now),_overview);
            if (page == "characters" && dataFile is not null)_charactersPane!.PreviewDetail(System.Text.Json.JsonSerializer.Deserialize<CompanionCharacterDetail>(File.ReadAllText(dataFile))!,mapsDirectory);
        }
        StartPosition = FormStartPosition.Manual;Location = new Point(-20000, -20000);Show();Application.DoEvents();PerformLayout();
        using var bitmap = new Bitmap(Width, Height);DrawToBitmap(bitmap, new Rectangle(0, 0, Width, Height));bitmap.Save(path);Close();
    }
}
