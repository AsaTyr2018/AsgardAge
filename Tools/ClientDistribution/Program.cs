using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using AAEmu.Commons.Utils.AAPak;
using AsgardLauncher;

if(args.Length!=6)throw new ArgumentException("Usage: ClientDistribution <original-index-tail> <base-pak-size> <patched-client-root> <original-binaries-root> <output-overlay.zip> <report.json>");
var original=new AAPak(args[0]);var root=Path.GetFullPath(args[2]);var current=new AAPak(Path.Combine(root,"game_pak"));
if(!original.isOpen||!current.isOpen||File.Exists(args[4]))throw new IOException("Cannot open input archives or output already exists.");
var entries=new List<ClientOverlayEntry>();var files=new List<ClientOverlayEntry>();
using(var zip=ZipFile.Open(args[4],ZipArchiveMode.Create))
{
    foreach(var item in current.pakFiles.Values.OrderBy(e=>e.name,StringComparer.Ordinal))
    {
        var exists=original.pakFiles.TryGetValue(item.name,out var old);
        if(exists&&old!.md5.SequenceEqual(item.md5)&&old.size==item.size)continue;
        if(!item.name.StartsWith("game/",StringComparison.Ordinal)||!UpdateProtocol.SafePath(item.name))throw new IOException("Unexpected modified client entry.");
        var file=$"payload/{entries.Count}.bin";
        using(var input=current.ExportFileAsStream(item))using(var output=zip.CreateEntry(file,CompressionLevel.Optimal).Open())input.CopyTo(output);
        using var hashInput=current.ExportFileAsStream(item);var sha=Convert.ToHexString(SHA256.HashData(hashInput));
        entries.Add(new(item.name,exists?Convert.ToHexString(old!.md5):"",sha,file));
    }
    foreach(var name in new[]{"Bin64/x2game.dll","Bin64/x2game-dev.dll"})
    {
        var before=Path.Combine(args[3],name.Replace('/',Path.DirectorySeparatorChar));var after=Path.Combine(root,name.Replace('/',Path.DirectorySeparatorChar));
        using var a=File.OpenRead(before);using var b=File.OpenRead(after);var ah=Convert.ToHexString(SHA256.HashData(a));var bh=Convert.ToHexString(SHA256.HashData(b));
        if(ah==bh)continue;
        var file=$"payload/binary-{files.Count}.bin";zip.CreateEntryFromFile(after,file,CompressionLevel.Optimal);files.Add(new(name,ah,bh,file));
    }
    var overlay=new ClientOverlay(1,long.Parse(args[1],System.Globalization.CultureInfo.InvariantCulture),Convert.ToHexString(SHA256.HashData(original._header.FAT.ToArray())),entries.ToArray(),files.ToArray());
    using var json=zip.CreateEntry("overlay.json").Open();JsonSerializer.Serialize(json,overlay);
}
original.ClosePak();current.ClosePak();
var report=new{pakEntries=entries.Count,binaries=files.Count,entries=entries.Select(e=>e.Target).ToArray(),bytes=new FileInfo(args[4]).Length};
File.WriteAllText(args[5],JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine(JsonSerializer.Serialize(new{report.pakEntries,report.binaries,report.bytes}));
