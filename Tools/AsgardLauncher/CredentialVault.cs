using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace AsgardLauncher;

internal static class CredentialVault
{
    private static string Prefix => "AsgardCompanion:"+(ServerProfile.Current.CredentialScope ?? ServerProfile.Current.Endpoint.Authority)+":";
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public uint Flags, Type;
        public string TargetName, Comment;
        public long LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist, AttributeCount;
        public IntPtr Attributes;
        public string TargetAlias, UserName;
    }
    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Write(ref Credential credential, uint flags);
    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Read(string target, uint type, uint flags, out IntPtr pointer);
    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Delete(string target, uint type, uint flags);
    [DllImport("advapi32.dll")] private static extern void CredFree(IntPtr pointer);
    public static void Save(string user, string password)
    {
        var buffer = Marshal.StringToCoTaskMemUni(password);
        try
        {
            var value = new Credential { Type = 1, TargetName = Prefix + user.ToLowerInvariant(), UserName = user,
                Comment = "Asgard Companion – vom Benutzer gespeichertes Spielkennwort", Persist = 2,
                CredentialBlob = buffer, CredentialBlobSize = checked((uint)password.Length * 2) };
            if (!Write(ref value, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        finally { Marshal.ZeroFreeCoTaskMemUnicode(buffer); }
    }
    public static string? Load(string user)
    {
        if (!Read(Prefix + user.ToLowerInvariant(), 1, 0, out var pointer))
        { if (Marshal.GetLastWin32Error() == 1168) return null;throw new Win32Exception(Marshal.GetLastWin32Error()); }
        try { var c = Marshal.PtrToStructure<Credential>(pointer);return Marshal.PtrToStringUni(c.CredentialBlob, (int)c.CredentialBlobSize / 2); }
        finally { CredFree(pointer); }
    }
    public static void Forget(string user)
    { if (!string.IsNullOrEmpty(user) && !Delete(Prefix + user.ToLowerInvariant(), 1, 0) && Marshal.GetLastWin32Error() != 1168) throw new Win32Exception(Marshal.GetLastWin32Error()); }
}

internal sealed record CompanionSettings(string Username, bool RememberPassword, string GamePath,
    string Language="en",string GameLanguage="en",bool ShowStartupTrailer=true)
{
    private static string PathName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Asgard", "Companion", "settings.json");
    public static string DefaultGame => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Bin64", "archeage.exe"));
    public static CompanionSettings Load()
    {
        try { return JsonSerializer.Deserialize<CompanionSettings>(File.ReadAllText(PathName)) ?? new("", false, DefaultGame); }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return new("", false, DefaultGame); }
    }
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
        File.WriteAllText(PathName + ".tmp", JsonSerializer.Serialize(this));File.Move(PathName + ".tmp", PathName, true);
    }
}
