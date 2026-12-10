using System.Text.Json;

namespace AsgardLauncher;

internal sealed record ClientInstallCatalog(int Schema,string Version,DateTimeOffset PublishedAt,DateTimeOffset ExpiresAt,
    UpdatePackage Archive,long UnpackedBytes,UpdatePackage Overlay,UpdatePackage Extractor,string ExecutableSha256,string? GoogleDriveFileId=null);
internal sealed record ClientOverlayEntry(string Target,string OriginalHash,string Sha256,string File);
internal sealed record ClientOverlay(int Schema,long PakSize,string PakIndexSha256,ClientOverlayEntry[] PakEntries,ClientOverlayEntry[] Files);

internal static class ClientInstallProtocol
{
    internal static bool Hash(string value)=>value is {Length:64}&&value.All(char.IsAsciiHexDigit);
    internal static ClientInstallCatalog Verify(byte[] document,DateTimeOffset now,string key=UpdateProtocol.PublicKey)
    {
        var c=UpdateProtocol.VerifyPayload<ClientInstallCatalog>(document,key);
        _=UpdateProtocol.Version(c.Version);
        if(c.Schema!=1||c.PublishedAt>now.AddMinutes(10)||c.ExpiresAt<=now||c.ExpiresAt>c.PublishedAt.AddDays(366)||
           c.UnpackedBytes is <=0 or >274877906944||!Hash(c.ExecutableSha256))throw new InvalidDataException("Invalid or expired client installation catalog.");
        foreach(var p in new[]{c.Archive,c.Overlay,c.Extractor})
            if(p is null||!UpdateProtocol.SafePath(p.Path)||!Hash(p.Sha256)||p.Size is <=0 or >137438953472)throw new InvalidDataException("Invalid client installation package.");
        if(c.Archive.Kind!="7z"||c.Overlay.Kind!="zip"||c.Extractor.Kind!="zip")throw new InvalidDataException("Unsupported client installation package.");
        if(c.GoogleDriveFileId is not null&&(c.GoogleDriveFileId.Length is <10 or >128||c.GoogleDriveFileId.Any(x=>!char.IsAsciiLetterOrDigit(x)&&x is not '-' and not '_')))throw new InvalidDataException("Invalid Google Drive source identifier.");
        return c;
    }
    // Windows paths must also reject device names, ADS, trailing dots/spaces and reparse traversal.
    internal static string Inside(string root,string relative)
    {
        if(!UpdateProtocol.SafePath(relative)||relative.Split('/').Any(p=>p.EndsWith('.')||
           new[]{"CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9","LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9"}.Contains(p.Split('.')[0],StringComparer.OrdinalIgnoreCase)))
            throw new InvalidDataException("Unsafe installation path.");
        root=Path.GetFullPath(root);var target=Path.GetFullPath(Path.Combine(root,relative.Replace('/',Path.DirectorySeparatorChar)));
        if(!target.StartsWith(Path.TrimEndingDirectorySeparator(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Unsafe installation path.");
        NoLinks(target);
        return target;
    }
    internal static void NoLinks(string path)
    {
        for(var item=new FileInfo(Path.GetFullPath(path));item is not null;item=item.Directory is {} d?new FileInfo(d.FullName):null)
            if((File.Exists(item.FullName)||Directory.Exists(item.FullName))&&(File.GetAttributes(item.FullName)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Installation paths cannot contain symbolic links or junctions.");
    }
    internal static ClientOverlay ReadOverlay(string file)
    {
        var c=JsonSerializer.Deserialize<ClientOverlay>(File.ReadAllText(file))??throw new InvalidDataException("Missing client overlay.");
        if(c.Schema!=1||c.PakSize<=0||!Hash(c.PakIndexSha256)||c.PakEntries is not {Length:>0 and <=4096}||c.Files is not {Length:<=64})throw new InvalidDataException("Invalid client overlay.");
        foreach(var group in new[]{c.PakEntries,c.Files})
        {
            if(group.Select(e=>e.Target).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=group.Length)throw new InvalidDataException("Duplicate overlay target.");
            foreach(var e in group)
                if(!UpdateProtocol.SafePath(e.Target)||!UpdateProtocol.SafePath(e.File)||!Hash(e.Sha256))throw new InvalidDataException("Unsafe client overlay entry.");
        }
        if(c.PakEntries.Any(e=>!e.Target.StartsWith("game/",StringComparison.Ordinal))||c.Files.Any(e=>e.Target is not "Bin64/x2game.dll" and not "Bin64/x2game-dev.dll"))throw new InvalidDataException("Unexpected overlay target.");
        if(c.PakEntries.Any(e=>e.OriginalHash.Length!=0&&(e.OriginalHash.Length!=32||e.OriginalHash.Any(c=>!char.IsAsciiHexDigit(c))))||c.Files.Any(e=>!Hash(e.OriginalHash)))throw new InvalidDataException("Invalid original file hash.");
        return c;
    }
}
