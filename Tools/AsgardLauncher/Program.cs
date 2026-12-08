using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using AAEmu.Login.Core.Services;

namespace AsgardLauncher;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var form = new LauncherForm();
        Application.Run(form);
    }
}

internal sealed record Challenge(string Nonce, string Salt, int Rounds);

internal sealed class LauncherForm : Form
{
    private readonly TextBox _user = new() { Text = "AsgardAdmin" };
    private readonly TextBox _password = new() { UseSystemPasswordChar = true };
    private readonly TextBox _game = new();
    private readonly Button _start = new() { Text = "ASGARD BETRETEN" };
    private readonly Label _status = new() { Text = "Server: 192.168.1.63 · intern" };
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(12) };

    public LauncherForm()
    {
        Text = "Asgard · ArcheAge 10.x";
        ClientSize = new Size(1040, 620); MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;
        var imageStream = typeof(LauncherForm).Assembly.GetManifestResourceStream("AsgardLauncher.Assets.asgard-coast.png")
            ?? throw new InvalidOperationException("Launcher illustration is missing.");
        using (imageStream)
        using (var source = Image.FromStream(imageStream))
            BackgroundImage = new Bitmap(source);
        BackgroundImageLayout = ImageLayout.Stretch;
        var client = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Bin64", "archeage.exe"));
        _game.Text = client;
        var panel = new Panel { Dock = DockStyle.Right, Width = 370, BackColor = Color.FromArgb(17, 34, 39), Padding = new Padding(30) };
        var gold = Color.FromArgb(224, 191, 131);
        var muted = Color.FromArgb(174, 193, 191);
        var heading = new Label { Text = "A S G A R D", Font = new Font("Georgia", 25, FontStyle.Bold), ForeColor = gold, AutoSize = true, Location = new Point(29, 48) };
        var subtitle = new Label { Text = "EINE ARCHEAGE-WELT", Font = new Font("Segoe UI", 9, FontStyle.Bold), ForeColor = muted, AutoSize = true, Location = new Point(33, 99) };
        var greeting = new Label { Text = "Dein Abenteuer wartet.", Font = new Font("Georgia", 15), ForeColor = Color.WhiteSmoke, AutoSize = true, Location = new Point(33, 146) };
        Label Caption(string text, int y) => new() { Text = text, AutoSize = true, Location = new Point(33, y), ForeColor = muted, Font = new Font("Segoe UI", 9, FontStyle.Bold) };
        void Field(TextBox field, int y, int width = 300) { field.SetBounds(33, y, width, 29); field.Font = new Font("Segoe UI", 11); field.BorderStyle = BorderStyle.FixedSingle; field.BackColor = Color.FromArgb(232, 232, 220); field.ForeColor = Color.FromArgb(22, 38, 40); }
        Field(_user, 211); Field(_password, 283); Field(_game, 355, 210);
        var browse = new Button { Text = "Wählen", Location = new Point(250, 354), Size = new Size(83, 29), FlatStyle = FlatStyle.Flat, ForeColor = gold, BackColor = Color.FromArgb(38, 59, 61) };
        browse.Click += (_, _) => { using var dialog = new OpenFileDialog { Filter = "ArcheAge|archeage.exe|Programme|*.exe", CheckFileExists = true }; if (dialog.ShowDialog(this) == DialogResult.OK) _game.Text = dialog.FileName; };
        _start.SetBounds(33, 413, 300, 50); _start.FlatStyle = FlatStyle.Flat; _start.FlatAppearance.BorderSize = 0;
        _start.BackColor = gold; _start.ForeColor = Color.FromArgb(21, 39, 38); _start.Font = new Font("Segoe UI", 10, FontStyle.Bold);
        _status.SetBounds(33, 484, 300, 70); _status.ForeColor = muted; _status.Font = new Font("Segoe UI", 9);
        panel.Controls.AddRange([heading, subtitle, greeting, Caption("KONTO", 186), _user, Caption("PASSWORT", 258), _password,
            Caption("SPIELCLIENT", 330), _game, browse, _start, _status]);
        Controls.Add(panel); AcceptButton = _start;
        _start.Click += async (_, _) => await LaunchAsync();
    }

    private async Task LaunchAsync()
    {
        var username = _user.Text.Trim(); var password = _password.Text;
        if (username.Length is < 1 or > 32 || username.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_') || password.Length == 0)
        { _status.Text = "Bitte ein gültiges Konto und Passwort eingeben."; return; }
        var path = _game.Text;
        if (!File.Exists(path) || !string.Equals(Path.GetFileName(path), "archeage.exe", StringComparison.OrdinalIgnoreCase))
        { _status.Text = "Bitte den 10.x-Client archeage.exe auswählen."; return; }
        _start.Enabled = false; _password.Clear(); _status.Text = "Anmeldung wird vorbereitet …";
        try
        {
            using var response = await Http.PostAsJsonAsync("http://192.168.1.63:1238/asgard/launcher/challenge", new { username });
            response.EnsureSuccessStatusCode();
            var challenge = await response.Content.ReadFromJsonAsync<Challenge>() ?? throw new InvalidOperationException("Leere Serverantwort");
            if (challenge.Nonce.Length != 43 || challenge.Salt.Length is < 1 or > 16 || challenge.Rounds is < 1000 or > 1_000_000)
                throw new InvalidOperationException("Ungültige Server-Challenge");
            var token = await Task.Run(() => CreateToken(username, password, challenge));
            var start = new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path)! };
            foreach (var argument in new[] { "-t", "-strUserToken=" + token, "-StrUserName=" + username,
                         "-PASSPORTSVRIP=192.168.1.63", "-sIp=192.168.1.63", "-sPort=1237", "-serverId=1", "-selectedServerId=1" })
                start.ArgumentList.Add(argument);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Spielprozess wurde nicht gestartet");
            await Task.Delay(TimeSpan.FromSeconds(3));
            _status.Text = process.HasExited
                ? "Der Client wurde kurz nach dem Start beendet. Bitte Clientvoraussetzungen prüfen."
                : "Client gestartet. Bitte auf die Anmeldung im Spiel warten.";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { _status.Text = "Start fehlgeschlagen: " + ex.Message; }
        finally { _start.Enabled = true; }
    }

    internal static string CreateToken(string username, string password, Challenge challenge)
    {
        var key = new byte[32];
        try
        {
            Sha256Crypt.ComputeRaw(password, challenge.Salt, challenge.Rounds, key);
            var message = Encoding.UTF8.GetBytes("asgard-launch-v1\n" + username + "\n" + challenge.Nonce);
            var proof = HMACSHA256.HashData(key, message);
            return challenge.Nonce + "." + Convert.ToBase64String(proof).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
}
