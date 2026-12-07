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
    private readonly TextBox _user = new() { Text = "AsgardAdmin", Dock = DockStyle.Fill };
    private readonly TextBox _password = new() { UseSystemPasswordChar = true, Dock = DockStyle.Fill };
    private readonly TextBox _game = new() { Dock = DockStyle.Fill };
    private readonly Button _start = new() { Text = "Asgard starten", AutoSize = true, Dock = DockStyle.Fill };
    private readonly Label _status = new() { Text = "Server: 192.168.1.63 · intern", AutoSize = true, Dock = DockStyle.Fill };
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(12) };

    public LauncherForm()
    {
        Text = "Asgard · ArcheAge 10.x";
        Width = 580; Height = 250; MinimumSize = new Size(480, 250);
        StartPosition = FormStartPosition.CenterScreen;
        var client = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Bin64", "archeage.exe"));
        _game.Text = client;
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 3, RowCount = 5 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.Controls.Add(new Label { Text = "Konto", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        grid.Controls.Add(_user, 1, 0); grid.SetColumnSpan(_user, 2);
        grid.Controls.Add(new Label { Text = "Passwort", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        grid.Controls.Add(_password, 1, 1); grid.SetColumnSpan(_password, 2);
        grid.Controls.Add(new Label { Text = "Client", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        grid.Controls.Add(_game, 1, 2);
        var browse = new Button { Text = "Auswählen", Dock = DockStyle.Fill };
        browse.Click += (_, _) => { using var dialog = new OpenFileDialog { Filter = "ArcheAge|archeage.exe|Programme|*.exe", CheckFileExists = true }; if (dialog.ShowDialog(this) == DialogResult.OK) _game.Text = dialog.FileName; };
        grid.Controls.Add(browse, 2, 2);
        grid.Controls.Add(_start, 1, 3); grid.SetColumnSpan(_start, 2);
        grid.Controls.Add(_status, 0, 4); grid.SetColumnSpan(_status, 3);
        Controls.Add(grid); AcceptButton = _start;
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
