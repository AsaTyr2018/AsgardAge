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
    private readonly TextBox _user = new(), _password = new() { UseSystemPasswordChar = true };
    private readonly CheckBox _remember = new() { Text = "Kennwort auf diesem PC speichern", AutoSize = true };
    private Label _status = new();
    private Panel _body = new();
    private Button _start = new();
    private string _page = "overview";
    private DataGridView? _grid;
    private TextBox? _search;
    private ComboBox? _seller, _sort, _category;
    private Label? _pagination;
    private Button? _previous, _next;
    private int _pageIndex = 1, _total, _generation;
    private bool _refreshing, _signingIn;
    private string? _lastItemQuery;
    private ComboBox? _tradeCharacter;
    private Button? _bidButton, _buyButton;
    private readonly Dictionary<ulong, CompanionAuction> _auctionRows = new();
    private bool _trading;
    private MapPane? _mapPane;
    private ProjectPane? _projectPane;
    private readonly Dictionary<string, Button> _navigation = new();
    private static readonly string[] Categories = ["Alle Kategorien", "Waffen", "Rüstung", "Schmuck", "Schiffe & Fahrzeuge", "Reittiere & Begleiter", "Wohnen & Dekoration", "Materialien", "Rezepte", "Sonstiges"];

    public LauncherForm(bool preview = false)
    {
        _preview = preview;
        _settings = preview ? new("Preview", false, CompanionSettings.DefaultGame) : CompanionSettings.Load();
        using var stream = typeof(LauncherForm).Assembly.GetManifestResourceStream("AsgardLauncher.Assets.asgard-coast.png")!;
        using var source = Image.FromStream(stream);_art = new Bitmap(source);
        Text = "Asgard Companion · ArcheAge";ClientSize = new Size(1280, 800);MinimumSize = new Size(1060, 720);
        StartPosition = FormStartPosition.CenterScreen;BackColor = Ink;ForeColor = Paper;Font = new Font("Segoe UI", 10);
        _tray.DoubleClick += (_, _) => { Show();WindowState = FormWindowState.Normal;Activate();_tray.Visible = false; };
        _timer.Tick += async (_, _) => { if (_session is not null && Visible && !_preview) await Run(() => RefreshPage()); };
        FormClosed += (_, _) => { _timer.Dispose();_tray.Dispose();_api.Dispose();_art.Dispose(); };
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
    private void ShowLogin()
    {
        _timer.Stop();_generation++;_session = null;_overview = null;_overviewAt = DateTime.MinValue;
        // Login controls are retained between sessions, so detach them before disposing the previous view.
        _user.Parent?.Controls.Remove(_user);_password.Parent?.Controls.Remove(_password);_remember.Parent?.Controls.Remove(_remember);
        Clear(this);BackgroundImage = _art;BackgroundImageLayout = ImageLayout.Stretch;
        var panel = new Panel { Dock = DockStyle.Right, Width = 440, BackColor = Ink, Padding = new Padding(38, 50, 38, 25) };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 12 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var height in new float[] { 70, 65, 35, 38, 30, 38, 46, 60, 110, 30 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        var heading = Label("A S G A R D", 28, Gold);heading.Font = new Font("Georgia", 28, FontStyle.Bold);
        layout.Controls.Add(heading, 0, 0);layout.Controls.Add(Label("Deine Welt. Immer griffbereit.\nCOMPANION · ARCHEAGE 10.x", 11, Muted), 0, 1);
        layout.Controls.Add(Label("SPIELKONTO", 10, Gold), 0, 2);Style(_user);_user.Text = _settings.Username;layout.Controls.Add(_user, 0, 3);
        layout.Controls.Add(Label("KENNWORT", 10, Gold), 0, 4);Style(_password);layout.Controls.Add(_password, 0, 5);
        _remember.ForeColor = Muted;_remember.Checked = _settings.RememberPassword;layout.Controls.Add(_remember, 0, 6);
        var signIn = Button("ANMELDEN", true);signIn.Dock = DockStyle.Fill;signIn.Margin = new Padding(0, 0, 0, 10);layout.Controls.Add(signIn, 0, 7);
        _status = Label("Melde dich an, um Charaktere und aktuelle Angebote aus Asgard zu sehen.", 10, Muted);_status.AutoSize = false;_status.Dock = DockStyle.Fill;layout.Controls.Add(_status, 0, 8);
        layout.Controls.Add(Label("PRIVATER PVE-SERVER · LAN", 9, Gold), 0, 9);
        panel.Controls.Add(layout);Controls.Add(panel);AcceptButton = signIn;
        _password.Clear();
        if (!_preview && _settings.RememberPassword && _settings.Username.Length > 0)
        { try { _password.Text = CredentialVault.Load(_settings.Username) ?? ""; } catch (Exception ex) { _status.Text = "Kennwortspeicher nicht verfügbar: " + ex.Message; } }
        signIn.Click += async (_, _) =>
        {
            if (_signingIn || _preview) return;_signingIn = true;signIn.Enabled = false;
            await Run(async () =>
            {
                var user = _user.Text.Trim();var password = _password.Text;
                if (user.Length is < 1 or > 32 || user.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_') || password.Length is < 1 or > 256)
                    throw new InvalidOperationException("Bitte ein gültiges Spielkonto und Kennwort eingeben.");
                _status.Text = "Anmeldung bei Asgard …";
                var session = await _api.Login(user, password);
                try
                {
                    if (_settings.Username.Length > 0 && !string.Equals(_settings.Username, user, StringComparison.OrdinalIgnoreCase)) CredentialVault.Forget(_settings.Username);
                    if (_remember.Checked) CredentialVault.Save(user, password);else CredentialVault.Forget(user);
                    _settings = new(user, _remember.Checked, _settings.GamePath);_settings.Save();
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
                { MessageBox.Show(this, "Anmeldung erfolgreich. Einstellungen konnten nicht gespeichert werden: " + ex.Message, "Asgard Companion"); }
                _password.Clear();_session = session;ShowCompanion();await RefreshPage();
            });
            _signingIn = false;if (!signIn.IsDisposed) signIn.Enabled = true;
        };
    }
    private void ShowCompanion()
    {
        _user.Parent?.Controls.Remove(_user);_password.Parent?.Controls.Remove(_password);_remember.Parent?.Controls.Remove(_remember);
        Clear(this);BackgroundImage = null;AcceptButton = null;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Margin = Padding.Empty, Padding = Padding.Empty };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 212));root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 85));root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));root.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        var nav = new Panel { Dock = DockStyle.Fill, BackColor = PanelColor, Padding = new Padding(20, 28, 20, 15), Margin = Padding.Empty };
        root.Controls.Add(nav, 0, 0);root.SetRowSpan(nav, 3);
        var navLayout = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        navLayout.Controls.Add(Label("A S G A R D", 18, Gold));navLayout.Controls.Add(Label("COMPANION", 9, Muted));
        _navigation.Clear();
        foreach (var (key, text) in new[] { ("overview", "Übersicht"), ("characters", "Meine Charaktere"), ("auctions", "Auktionshaus"), ("items", "Gegenstände"), ("map", "Karte & Routen"), ("project", "Projektmonitor"), ("settings", "Einstellungen") })
        { var b = Button(text);b.Width = 172;b.Height = 45;b.Margin = new Padding(0, 12, 0, 0);b.TextAlign = ContentAlignment.MiddleLeft;b.FlatAppearance.BorderSize = 0;b.Click += async (_, _) => await Run(async () => { Navigate(key);await RefreshPage(); });navLayout.Controls.Add(b);_navigation[key] = b; }
        var tray = Button("In den Tray");tray.Width = 172;tray.Margin = new Padding(0, 55, 0, 0);tray.Click += (_, _) => { _tray.Visible = true;Hide(); };navLayout.Controls.Add(tray);nav.Controls.Add(navLayout);
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(24, 20, 18, 12), Margin = Padding.Empty };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 172));header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
        header.Controls.Add(Label($"Willkommen, {_session!.Username}", 16, Gold), 0, 0);
        _start = Button("SPIEL STARTEN", true);header.Controls.Add(_start, 1, 0);_start.Click += async (_, _) => await Run(StartGame);
        var logout = Button("Abmelden");logout.Width = 104;header.Controls.Add(logout, 2, 0);logout.Click += async (_, _) =>
        { logout.Enabled = false;try { await _api.Logout(); } catch { }if (!IsDisposed) ShowLogin(); };
        root.Controls.Add(header, 1, 0);
        _body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 0, 24, 12), Margin = Padding.Empty };root.Controls.Add(_body, 1, 1);
        _status = Label("Mit Asgard verbunden · Aktualisierung alle 5 Sekunden", 9, Muted);_status.Dock = DockStyle.Fill;_status.AutoSize = false;_status.Padding = new Padding(24, 8, 0, 0);root.Controls.Add(_status, 1, 2);
        Controls.Add(root);Navigate("overview");if (!_preview) _timer.Start();
    }
    private void Navigate(string page)
    {
        _generation++;_page = page;_pageIndex = 1;_grid = null;_search = null;_seller = _sort = _category = null;_lastItemQuery = null;
        Clear(_body);foreach (var (key, button) in _navigation) { button.BackColor = key == page ? Gold : PanelColor;button.ForeColor = key == page ? Ink : Paper; }
        if (page == "overview") { ShowOverview();return; }
        if (page == "settings") { ShowSettings();return; }
        _mapPane = null;_projectPane = null;
        if (page == "map") { _mapPane=new MapPane(_api);_body.Controls.Add(_mapPane);return; }
        if (page == "project") { _projectPane=new ProjectPane(_api);_body.Controls.Add(_projectPane);return; }
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));layout.RowStyles.Add(new RowStyle(SizeType.Absolute, page == "characters" ? 0 : 54));layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute, page == "auctions" ? 90 : 44));
        layout.Controls.Add(Label(page == "auctions" ? "Auktionshaus\nAktuelle Angebote – ohne Suchanfrage, automatisch aktualisiert" : page == "items" ? "Gegenstandsdatenbank\nDurchstöbere den tatsächlichen Asgard-Spielbestand" : "Meine Charaktere\nEigene Figuren und zuletzt gespeicherter Stand; online live", 13, Gold), 0, 0);
        _grid = Grid();layout.Controls.Add(_grid, 0, 2);
        var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        if (page != "characters")
        {
            _search = new TextBox { Width = 220, PlaceholderText = "Name oder Gegenstands-ID …", Font = new Font("Segoe UI", 11) };filters.Controls.Add(_search);
            _category = Combo(Categories);_category.Width = 185;filters.Controls.Add(_category);
            if (page == "auctions") { _seller = Combo(["Alle Anbieter", "Spielerangebote", "Botangebote"]);_seller.Width = 150;filters.Controls.Add(_seller);_sort = Combo(["Neu eingestellt", "Preis je Stück", "Endet bald", "Name"]);_sort.Width = 145;filters.Controls.Add(_sort); }
            var apply = Button("Anwenden");apply.Width = 105;apply.Height = 31;filters.Controls.Add(apply);apply.Click += async (_, _) => await Run(async () => { _pageIndex = 1;_lastItemQuery = null;await RefreshPage(); });
            _search.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true;_pageIndex = 1;_lastItemQuery = null;await Run(() => RefreshPage()); } };
            foreach (var combo in new[] { _category, _seller, _sort }.OfType<ComboBox>()) combo.SelectedIndexChanged += async (_, _) => await Run(async () => { _pageIndex = 1;_lastItemQuery = null;await RefreshPage(); });
            layout.Controls.Add(filters, 0, 1);
        }
        var pager = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
        _previous = Button("‹ Zurück");_previous.Width = 100;_previous.Height = 32;_next = Button("Weiter ›");_next.Width = 100;_next.Height = 32;
        _pagination = Label("Wird geladen …", 10, Muted);_pagination.Padding = new Padding(8, 7, 0, 0);
        if (page != "characters") { pager.Controls.Add(_previous);pager.Controls.Add(_next); }
        pager.Controls.Add(_pagination);layout.Controls.Add(pager, 0, 3);_body.Controls.Add(layout);
        if (page == "auctions")
        {
            layout.Controls.Remove(pager);
            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
            bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));bottom.Controls.Add(pager, 0, 0);
            var trade = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 5, 0, 0) };
            _tradeCharacter = new ComboBox { Width = 235, DropDownStyle = ComboBoxStyle.DropDownList };
            trade.Controls.Add(_tradeCharacter);
            var bid = Button("Bieten");_bidButton = bid;bid.Width = 105;bid.Height = 32;bid.Click += async (_, _) => await Run(() => Trade(false));trade.Controls.Add(bid);
            var buy = Button("Sofort kaufen", true);_buyButton = buy;buy.Width = 150;buy.Height = 32;buy.Click += async (_, _) => await Run(() => Trade(true));trade.Controls.Add(buy);
            _tradeCharacter.SelectedIndexChanged += (_, _) => UpdateTradeButtons();RefreshTradeCharacters();
            var note = Label("Handel mit eigenem Charakter online · Zustellung per Spielpost", 9, Muted);note.Padding = new Padding(4, 7, 0, 0);trade.Controls.Add(note);
            bottom.Controls.Add(trade, 0, 1);layout.Controls.Add(bottom, 0, 3);
        }
        _previous.Click += async (_, _) => await Run(async () => { if (_pageIndex > 1) _pageIndex--;_lastItemQuery = null;await RefreshPage(); });
        _next.Click += async (_, _) => await Run(async () => { if (_pageIndex * 100 < _total) _pageIndex++;_lastItemQuery = null;await RefreshPage(); });
        if (page == "auctions") Columns("Gegenstand", "Qualität", "Stück", "Sofortkauf", "Je Stück", "Gebot", "Anbieter", "Restzeit");
        else if (page == "items") Columns("ID", "Gegenstand", "Kategorie", "Level", "Benötigt", "Stapel", "Bindung");
        else Columns("Name", "Level", "Volk", "Skillsets", "Gold", "Bank", "Status");
    }
    private static ComboBox Combo(string[] values)
    { var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 10), Margin = new Padding(8, 0, 0, 0) };c.Items.AddRange(values);c.SelectedIndex = 0;return c; }
    private static DataGridView Grid()
    {
        var g = new DataGridView { Dock = DockStyle.Fill, BackgroundColor = Ink, BorderStyle = BorderStyle.None, ReadOnly = true,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false, MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            EnableHeadersVisualStyles = false, GridColor = PanelColor, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            ColumnHeadersHeight = 42, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing };
        g.DefaultCellStyle = new DataGridViewCellStyle { BackColor = Ink, ForeColor = Paper, SelectionBackColor = Color.FromArgb(44, 75, 79), SelectionForeColor = Color.White, Font = new Font("Segoe UI", 10), Padding = new Padding(6, 0, 0, 0) };
        g.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(15, 33, 40);g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = PanelColor, ForeColor = Gold, Font = new Font("Segoe UI", 9, FontStyle.Bold), Padding = new Padding(5) };g.RowTemplate.Height = 38;return g;
    }
    private void Columns(params string[] names)
    { foreach (var name in names) { var index = _grid!.Columns.Add(name, name);var c = _grid.Columns[index];c.SortMode = DataGridViewColumnSortMode.NotSortable;c.FillWeight = name is "Gegenstand" or "Skillsets" ? 220 : name is "Stück" or "Level" or "ID" ? 55 : 100; } }
    private void Rows(IEnumerable<(object Id, object[] Values, string Detail)> entries)
    {
        if (_grid is null) return;
        var selected = _grid.CurrentRow?.Tag;var scroll = _grid.FirstDisplayedScrollingRowIndex;_grid.SuspendLayout();_grid.Rows.Clear();
        DataGridViewRow? restored = null;
        foreach (var row in entries) { var i = _grid.Rows.Add(row.Values);_grid.Rows[i].Tag = row.Id;foreach (DataGridViewCell cell in _grid.Rows[i].Cells) cell.ToolTipText = row.Detail;if (Equals(selected, row.Id)) restored = _grid.Rows[i]; }
        if (restored is not null) _grid.CurrentCell = restored.Cells[0];
        else if (selected is not null) { _grid.CurrentCell = null;_grid.ClearSelection(); }
        if (scroll >= 0 && scroll < _grid.Rows.Count) _grid.FirstDisplayedScrollingRowIndex = scroll;_grid.ResumeLayout();
    }
    private void ShowOverview()
    {
        Clear(_body);var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 195));layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 115));layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var hero = new Panel { Dock = DockStyle.Fill, BackgroundImage = _art, BackgroundImageLayout = ImageLayout.Stretch, Margin = new Padding(0, 0, 0, 20) };
        var title = Label("DEIN ABENTEUER WARTET", 23, Gold);title.BackColor = Ink;title.Padding = new Padding(16);title.Location = new Point(20, 26);hero.Controls.Add(title);layout.Controls.Add(hero, 0, 0);
        var stats = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3 };
        foreach (var s in new[] { ("CHARAKTERE", _overview?.Characters.Length.ToString() ?? "…"), ("ANGEBOTE IM AUKTIONSHAUS", _overview?.AuctionCount.ToString("N0") ?? "…"), ("SPIELER ONLINE", _overview?.OnlinePlayers.ToString() ?? "…") })
        { stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));var p = new Panel { Dock = DockStyle.Fill, BackColor = PanelColor, Margin = new Padding(0, 0, 12, 12), Padding = new Padding(16) };var v = Label(s.Item2, 24, Gold);v.Dock = DockStyle.Top;var caption = Label(s.Item1, 9, Muted);caption.Dock = DockStyle.Bottom;p.Controls.Add(v);p.Controls.Add(caption);stats.Controls.Add(p); }
        layout.Controls.Add(stats, 0, 1);
        var wallet = Label(_overview is null ? "Deine Spieldaten werden geladen …" : $"DEIN KONTO\nLoyalität  {_overview.Loyalty:N0}     Credits  {_overview.Credits:N0}\nArbeitskraft  {_overview.Labor:N0}     Online-Arbeitskraft  {_overview.LocalLabor:N0}", 12, Paper);wallet.Padding = new Padding(4, 12, 0, 0);layout.Controls.Add(wallet, 0, 2);
        var shortcuts = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(0, 12, 0, 0) };
        foreach (var (key, text) in new[] { ("auctions", "Angebote entdecken"), ("characters", "Meine Charaktere"), ("items", "Gegenstände suchen") })
        { var b = Button(text, key == "auctions");b.Width = 205;b.Click += async (_, _) => await Run(async () => { Navigate(key);await RefreshPage(); });shortcuts.Controls.Add(b); }
        layout.Controls.Add(shortcuts, 0, 3);_body.Controls.Add(layout);
    }
    private void ShowSettings()
    {
        var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        layout.Controls.Add(Label("Einstellungen", 24, Gold));layout.Controls.Add(Label("ArcheAge-Client", 12));
        var path = new TextBox { Text = _settings.GamePath, Width = 720 };Style(path);path.Dock = DockStyle.None;layout.Controls.Add(path);
        var browse = Button("Client auswählen");browse.Click += (_, _) => { using var dialog = new OpenFileDialog { Filter = "ArcheAge|archeage.exe", CheckFileExists = true };if (dialog.ShowDialog(this) == DialogResult.OK) path.Text = dialog.FileName; };layout.Controls.Add(browse);
        var save = Button("Pfad speichern", true);save.Margin = new Padding(0, 15, 0, 25);save.Click += async (_, _) => await Run(() => { ValidateGame(path.Text);_settings = _settings with { GamePath = Path.GetFullPath(path.Text) };_settings.Save();_status.Text = "Clientpfad gespeichert.";return Task.CompletedTask; });layout.Controls.Add(save);
        layout.Controls.Add(Label("Kennwortspeicher", 14, Gold));layout.Controls.Add(Label(_settings.RememberPassword ? "Das Kennwort liegt im geschützten Windows-Anmeldeinformationsspeicher." : "Für dieses Konto wird kein Kennwort gespeichert.", 10, Muted));
        var forget = Button("Kennwort entfernen");forget.Width = 235;forget.Enabled = _settings.RememberPassword;
        forget.Click += async (_, _) => await Run(() => { CredentialVault.Forget(_settings.Username);_settings = _settings with { RememberPassword = false };_settings.Save();forget.Enabled = false;_status.Text = "Gespeichertes Kennwort entfernt.";return Task.CompletedTask; });layout.Controls.Add(forget);
        var details = Label($"Asgard Companion 0.2.0\nServer: asgard10.lenz.internal · LAN\nLive-Daten: Aktualisierung alle 5 Sekunden\nSitzung gültig bis {_session!.ExpiresAt.ToLocalTime():dd.MM.yyyy HH:mm}", 10, Muted);details.Margin = new Padding(0, 35, 0, 0);layout.Controls.Add(details);_body.Controls.Add(layout);
    }
    private CompanionQuery Query() => new(_search?.Text.Trim() ?? "", _pageIndex, 100,
        _seller?.SelectedIndex switch { 1 => "players", 2 => "bots", _ => "all" },
        _sort?.SelectedIndex switch { 1 => "price", 2 => "ending", 3 => "name", _ => "newest" },
        _category is { SelectedIndex: > 0 } ? _category.Text : "all");
    private async Task RefreshPage()
    {
        if (_refreshing || _preview || _session is null) return;_refreshing = true;var generation = _generation;var page = _page;
        try
        {
            if (DateTime.UtcNow - _overviewAt > TimeSpan.FromSeconds(30)) { var overview = await _api.Overview();if (generation != _generation) return;_overview = overview;_overviewAt = DateTime.UtcNow;if (page == "auctions") RefreshTradeCharacters(); }
            if (generation != _generation) return;
            if (page == "overview") ShowOverview();
            else if (page == "characters")
            { Rows(_overview!.Characters.Select(c => ((object)c.Id, new object[] { c.Name, c.Level, c.Race, c.Abilities, Money(c.Money), Money(c.BankMoney), c.Online ? $"Online · Zone {c.ZoneId}" : "Offline" }, $"Charakter-ID {c.Id}\n{c.Abilities}")));_pagination!.Text = $"{_overview.Characters.Length} eigene Charaktere"; }
            else if (page == "auctions")
            {
                var result = await _api.Auctions(Query());if (generation != _generation) return;
                if (result is not null) ApplyAuctions(result);
            }
            else if (page == "items")
            {
                var query = Query();var key = query.ToString();if (key != _lastItemQuery) { var result = await _api.Items(query);if (generation != _generation) return;ApplyItems(result);_lastItemQuery = key; }
            }
            else if (page == "map" && _mapPane is not null) await _mapPane.RefreshLive();
            else if (page == "project" && _projectPane is not null) await _projectPane.RefreshLive();
            _status.Text = $"Mit Asgard verbunden · zuletzt geprüft {DateTime.Now:HH:mm:ss} · {_overview?.LoadedZones}/{_overview?.AvailableZones} Weltzonen geladen";
        }
        finally { _refreshing = false; }
    }
    private void ApplyAuctions(CompanionPage<CompanionAuction> page)
    {
        _auctionRows.Clear();foreach (var entry in page.Entries) _auctionRows[entry.Id] = entry;
        Rows(page.Entries.Select(a => ((object)a.Id, new object[] { a.Name, $"Grad {a.Grade}", a.Quantity, Money(a.BuyoutPrice), a.BuyoutPrice > 0 ? Money(a.BuyoutPrice / a.Quantity) : "—", Money(Math.Max(a.BidPrice, a.StartPrice)), a.IsBot ? "AsgardMarket · Bot" : a.Seller, Remaining(a.EndsAt) },
            $"{a.Name}\nItem-ID {a.ItemId} · Angebot {a.Id}\n{a.Category} · Level {a.Level}\nAnbieter: {a.Seller}\nEingestellt: {a.PostedAt.ToLocalTime():g}\nEnde: {a.EndsAt.ToLocalTime():g}")));
        Pagination(page.Total, page.Page);
    }
    private sealed record CharacterChoice(uint Id, string Name) { public override string ToString() => Name; }
    private void RefreshTradeCharacters()
    {
        if (_tradeCharacter is null || _tradeCharacter.IsDisposed) return;
        var selected = (_tradeCharacter.SelectedItem as CharacterChoice)?.Id;
        _tradeCharacter.Items.Clear();
        foreach (var character in _overview?.Characters ?? []) _tradeCharacter.Items.Add(new CharacterChoice(character.Id, character.Name + (character.Online ? " · online" : " · offline")));
        var index = _tradeCharacter.Items.Cast<CharacterChoice>().ToList().FindIndex(c => c.Id == selected);
        if (_tradeCharacter.Items.Count > 0) _tradeCharacter.SelectedIndex = Math.Max(0, index);
        UpdateTradeButtons();
    }
    private void UpdateTradeButtons()
    {
        var id = (_tradeCharacter?.SelectedItem as CharacterChoice)?.Id;
        var online = _overview?.Characters.Any(c => c.Id == id && c.Online) == true;
        if (_bidButton is not null) _bidButton.Enabled = online;
        if (_buyButton is not null) _buyButton.Enabled = online;
    }
    private async Task Trade(bool buy)
    {
        if (_preview || _trading) return;
        if (_tradeCharacter?.SelectedItem is not CharacterChoice character) throw new InvalidOperationException("Bitte einen eigenen Charakter auswählen.");
        if (_grid?.CurrentRow?.Tag is not ulong id || !_auctionRows.TryGetValue(id, out var lot)) throw new InvalidOperationException("Bitte zuerst ein Angebot auswählen.");
        if (buy && lot.BuyoutPrice <= 0) throw new InvalidOperationException("Dieses Angebot hat keinen Sofortkaufpreis.");
        var amount = lot.BuyoutPrice;
        if (!buy)
        {
            using var dialog = new Form { Text = "Gebot abgeben", ClientSize = new Size(460, 245), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, BackColor = Ink, ForeColor = Paper };
            var label = Label($"{lot.Quantity} × {lot.Name}\nGebot in Gold (4 Nachkommastellen = Kupfer)", 11, Gold);label.Location = new Point(20, 20);label.MaximumSize = new Size(420, 75);dialog.Controls.Add(label);
            var minimum = Math.Max(1L, Math.Max(lot.StartPrice, lot.BidPrice + 1));
            var value = new NumericUpDown { Location = new Point(20, 105), Width = 300, DecimalPlaces = 4, Increment = 0.0001m, Minimum = 0.0001m, Maximum = 100000000m, Value = Math.Min(100000000m, minimum / 10000m), Font = new Font("Segoe UI", 12) };dialog.Controls.Add(value);
            var ok = Button("Gebot prüfen", true);ok.Location = new Point(20, 175);ok.DialogResult = DialogResult.OK;dialog.Controls.Add(ok);dialog.AcceptButton = ok;
            var cancel = Button("Abbrechen");cancel.Location = new Point(195, 175);cancel.DialogResult = DialogResult.Cancel;dialog.Controls.Add(cancel);dialog.CancelButton = cancel;
            if (dialog.ShowDialog(this) != DialogResult.OK) return;amount = decimal.ToInt64(value.Value * 10000m);
            if (lot.BuyoutPrice > 0 && amount >= lot.BuyoutPrice) throw new InvalidOperationException("Das Gebot erreicht den Sofortkaufpreis. Bitte dafür ausdrücklich »Sofort kaufen« verwenden.");
        }
        if (MessageBox.Show(this, $"{lot.Quantity} × {lot.Name}\nCharakter: {character.Name}\n{(buy ? "Sofortkauf" : "Gebot")}: {Money(amount)}\n\nVerbindlich bestätigen?", buy ? "Sofortkauf bestätigen" : "Gebot bestätigen", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _trading = true;
        try
        {
            var request = new CompanionTradeRequest(Guid.NewGuid(), character.Id, lot.Id, buy ? "buyout" : "bid", amount,
                lot.BuyoutPrice, lot.BidPrice, lot.Quantity, lot.ItemInstanceId);
            var receipt = await _api.Trade(request);_overviewAt = DateTime.MinValue;
            await RefreshPage();MessageBox.Show(this, receipt.Message + (receipt.Success ? $"\nAbgebucht: {Money(receipt.Charged)}" : ""), "Asgard Auktionshaus", MessageBoxButtons.OK, receipt.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        { _status.Text = "Antwort unklar. Vor einem erneuten Handel bitte Angebot, Gold und Spielpost prüfen."; }
        finally { _trading = false; }
    }
    private void ApplyItems(CompanionPage<CompanionItem> page)
    { Rows(page.Entries.Select(i => ((object)i.Id, new object[] { i.Id, i.Name, i.Category, i.Level, i.RequiredLevel, i.StackSize, i.Binding }, $"{i.Name}\nAn Händler verkäuflich: {(i.Sellable ? "Ja" : "Nein")} · Aufwertbar: {(i.Gradable ? "Ja" : "Nein")}")));Pagination(page.Total, page.Page); }
    private void Pagination(int total, int page)
    { _total = total;_pageIndex = page;_pagination!.Text = $"{total:N0} Einträge · Seite {page} / {Math.Max(1, (total + 99) / 100)}";_previous!.Enabled = page > 1;_next!.Enabled = page * 100 < total; }
    private static string Remaining(DateTimeOffset end) { var t = end - DateTimeOffset.UtcNow;return t.TotalSeconds <= 0 ? "Abgelaufen" : t.TotalDays >= 1 ? $"{(int)t.TotalDays}d {t.Hours}h" : t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes}m" : $"{Math.Max(1, t.Minutes)}m"; }
    internal static string Money(long copper) => copper <= 0 ? "—" : $"{copper / 10000:N0}g {copper / 100 % 100:00}s {copper % 100:00}c";
    private static void ValidateGame(string path)
    { if (!File.Exists(path) || !string.Equals(Path.GetFileName(path), "archeage.exe", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Bitte den 10.x-Client archeage.exe in den Einstellungen auswählen."); }
    private async Task StartGame()
    {
        if (_preview) return;ValidateGame(_settings.GamePath);
        if (Process.GetProcessesByName("archeage").Any()) throw new InvalidOperationException("ArcheAge läuft bereits. Der Companion bleibt für dich geöffnet.");
        _start.Enabled = false;
        try
        {
            var launch = await _api.Launch();var start = new ProcessStartInfo(_settings.GamePath) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(_settings.GamePath)! };
            foreach (var argument in new[] { "-t", "-strUserToken=" + launch.Token, "-StrUserName=" + launch.Username, "-PASSPORTSVRIP=" + launch.Host, "-sIp=" + launch.Host, "-sPort=" + launch.Port, "-serverId=" + launch.ServerId, "-selectedServerId=" + launch.ServerId }) start.ArgumentList.Add(argument);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Spiel konnte nicht gestartet werden.");
            _status.Text = "ArcheAge wurde gestartet. Dein Companion bleibt geöffnet.";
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
    internal void RenderPreview(string path, string page, string? dataFile=null, string? mapsDirectory=null)
    {
        if (!_preview) throw new InvalidOperationException();
        using var previewImage=page=="map" && mapsDirectory is not null ? Image.FromFile(Path.Combine(mapsDirectory,"z9.png")) : null;
        if (page != "login")
        {
            _session = new("preview-only", "AsgardAdmin", DateTimeOffset.Now.AddHours(8));
            _overview = new("AsgardAdmin", 2, 5, 133, 2000, 1980, 0, 1250, 500, [new(1001, "Testme", 55, "Ferre", "Battlerage / Defense / Vitalism", 12345678, 25000000, false, 0)]);
            ShowCompanion();Navigate(page);
            if(page=="map" && dataFile is not null && previewImage is not null)
            {
                using var data=System.Text.Json.JsonDocument.Parse(File.ReadAllText(dataFile));
                var atlas=System.Text.Json.JsonSerializer.Deserialize<CompanionAtlas>(data.RootElement.GetProperty("Atlas").GetRawText())!;
                var map=atlas.Maps.Single(m=>m.Key=="z9");
                _mapPane!.Preview(atlas with { Maps=[map] },previewImage);
            }
            if(page=="project" && dataFile is not null)
                _projectPane!.Display(System.Text.Json.JsonSerializer.Deserialize<CompanionProject>(File.ReadAllText(dataFile))!);
            if (page == "auctions") ApplyAuctions(new(Enumerable.Range(1, 15).Select(i => new CompanionAuction((ulong)i, (uint)(1000+i), new[] { "Lumber", "Stone Brick", "Iron Ingot", "Scroll: Farm Freighter", "Stormwraith Kirin" }[(i-1)%5], i%8, 15, "Materialien", 100, 15000, 0, 35000, "AsgardMarket", true, DateTimeOffset.Now.AddMinutes(-i), DateTimeOffset.Now.AddHours(20))).ToArray(), 2000, 1, 100, DateTimeOffset.Now));
            if (page == "characters") Rows(_overview.Characters.Select(c => ((object)c.Id, new object[] { c.Name, c.Level, c.Race, c.Abilities, Money(c.Money), Money(c.BankMoney), "Offline" }, "Preview")));
        }
        StartPosition = FormStartPosition.Manual;Location = new Point(-20000, -20000);Show();Application.DoEvents();PerformLayout();
        using var bitmap = new Bitmap(Width, Height);DrawToBitmap(bitmap, new Rectangle(0, 0, Width, Height));bitmap.Save(path);Close();
    }
}
