using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace AsgardLauncher;

/// <summary>Changes only the locale setting, preserving the native config's substitution encoding.</summary>
internal static class ClientLocale
{
    private static readonly byte[] Cipher=[
        0x45,0x41,0x56,0x09,0x5B,0x36,0x1E,0x0E,0x16,0x03,0x10,0x19,0x20,0x13,0x07,0x1C,
        0x0A,0x37,0x22,0x0D,0x38,0x2D,0x08,0x1B,0x4D,0x0B,0x58,0x17,0x0F,0x55,0x06,0x53,
        0x0C,0x46,0x12,0x2E,0x43,0x25,0x54,0x32,0x3D,0x2F,0x5D,0x39,0x30,0x15,0x23,0x29,
        0x2C,0x35,0x27,0x3F,0x59,0x31,0x05,0x11,0x14,0x2B,0x3C,0x51,0x3A,0x28,0x50,0x33,
        0x42,0x01,0x40,0x24,0x47,0x00,0x21,0x44,0x4A,0x4E,0x48,0x4C,0x4B,0x18,0x49,0x52,
        0x3E,0x3B,0x4F,0x1F,0x26,0x1D,0x02,0x5A,0x1A,0x34,0x57,0x04,0x5E,0x2A,0x5C,0x00];
    internal static string Native(string language)=>language switch {"en"=>"en_us","de"=>"de",_=>throw new ArgumentException("Only English and German are supported.")};
    internal static string Transform(string line)
    {
        if(line.StartsWith("--",StringComparison.Ordinal))return line;
        return new string(line.Select(c=>c>=32&&c<128?(char)(Cipher[c-32]+32):c).ToArray());
    }
    internal static byte[] Render(byte[] original,string language)
    {
        var locale=Native(language);var text=new UTF8Encoding(false,true).GetString(original);
        var lines=Regex.Matches(text,@"[^\r\n]*(?:\r\n|\n|\r|$)").Cast<Match>().Where(m=>m.Length>0).Select(m=>m.Value).ToList();
        var setting=new Regex(@"^\s*(locale|r_driver|r_width|r_height|r_fullscreen)\s*=",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        var plain=lines.Count(l=>setting.IsMatch(l));var encoded=lines.Count(l=>setting.IsMatch(Transform(l)));
        if(plain==0&&encoded==0&&lines.Any(l=>!string.IsNullOrWhiteSpace(l)&&!l.StartsWith("--",StringComparison.Ordinal)))
            throw new InvalidDataException("Unrecognized client settings encoding.");
        var useCipher=encoded>plain||original.Length==0;
        var indices=Enumerable.Range(0,lines.Count).Where(i=>Regex.IsMatch(useCipher?Transform(lines[i]):lines[i],@"^\s*locale\s*=",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)).ToArray();
        if(indices.Length>1)throw new InvalidDataException("Multiple locale settings; no change made.");
        var entry="locale = "+locale;
        if(useCipher)entry=Transform(entry);
        if(indices.Length==1)
        {
            var old=lines[indices[0]];var newline=old.EndsWith("\r\n",StringComparison.Ordinal)?"\r\n":old.EndsWith('\n')?"\n":old.EndsWith('\r')?"\r":"";
            lines[indices[0]]=entry+newline;
        }
        else
        {
            if(lines.Count>0&&!lines[^1].EndsWith('\n')&&!lines[^1].EndsWith('\r'))lines[^1]+="\r\n";
            lines.Add(entry+"\r\n");
        }
        return new UTF8Encoding(false).GetBytes(string.Concat(lines));
    }
    internal static void Apply(string language,string? settingsPath=null)
    {
        if(Process.GetProcessesByName("archeage").Length!=0)throw new InvalidOperationException("The game must be closed before its language can be changed.");
        var path=settingsPath??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"ArcheAge","system.cfg");
        var original=File.Exists(path)?File.ReadAllBytes(path):[];var updated=Render(original,language);
        if(original.SequenceEqual(updated))return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary=path+".asgard-language-new";var backup=path+".asgard-language-backup";
        if(File.Exists(temporary))throw new IOException("A pending language settings file exists; inspect it first.");
        File.WriteAllBytes(temporary,updated);
        if(File.Exists(path))
        {
            if(!original.SequenceEqual(File.ReadAllBytes(path))){File.Delete(temporary);throw new IOException("Client settings changed concurrently; no replacement made.");}
            // A single, bounded rollback of the immediately previous settings.
            File.Replace(temporary,path,backup);
        }
        else File.Move(temporary,path);
    }
}
