using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using AAEmu.Commons.Utils.AAPak;

if(args.Length>0&&args[0] is "--intro-media" or "--remove-intro-media")
{
    NativeIntroMedia.Run(args);return;
}

if(args.Length==4&&args[0]=="--export")
{
    var requests=JsonSerializer.Deserialize<string[]>(File.ReadAllText(args[2]))??throw new IOException("Empty export manifest");
    var exportRoot=Path.GetFullPath(args[3]);if(Directory.Exists(exportRoot))throw new IOException("Export destination exists");
    Directory.CreateDirectory(exportRoot);var archive=new AAPak(args[1]);
    if(!archive.isOpen)throw new IOException("Cannot open archive");
    try
    {
        foreach(var name in requests)
        {
            var destination=Path.GetFullPath(Path.Combine(exportRoot,name));
            if(!name.StartsWith("game/",StringComparison.Ordinal)||!destination.StartsWith(exportRoot+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("Unsafe export path");
            var entry=archive.pakFiles.Values.Single(x=>x.name==name);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using var input=archive.ExportFileAsStream(entry);using var output=File.Create(destination);input.CopyTo(output);
        }
    }
    finally{archive.ClosePak();}
    Console.WriteLine($"Exported {requests.Length} selected entries.");return;
}

var databaseMode = args.Length == 4 && args[0] == "--database";
var localizationMode=args.Length==4&&args[0]=="--localization";
var splashMode=args.Length==4&&args[0]=="--splash";
if (databaseMode||localizationMode||splashMode) args = args.Skip(1).ToArray();
if (args.Length == 2 && args[0] is "--selftest" or "--selftest-splash")
{
    splashMode=args[0]=="--selftest-splash";
    var testRoot = Path.GetFullPath(args[1]);
    if (Directory.Exists(testRoot)) throw new IOException("Test directory exists");
    Directory.CreateDirectory(testRoot);
    var archive = Path.Combine(testRoot, "game_pak");
    var test = new AAPak(archive, openAsReadOnly: false, createAsNewPak: true);
    var before = splashMode ? new byte[1536576] : new byte[] { 1, 2, 3, 4 };
    if(splashMode)
    {
        "DDS "u8.CopyTo(before);BitConverter.GetBytes(124u).CopyTo(before,4);
        BitConverter.GetBytes(1200u).CopyTo(before,12);BitConverter.GetBytes(1920u).CopyTo(before,16);
        BitConverter.GetBytes(11u).CopyTo(before,28);"DXT1"u8.CopyTo(before.AsSpan(84));
    }
    var changed = before.ToArray();changed[^1]^=1;
    var entry = splashMode ? "game/ui/login_stage/background/game_grade.dds" : "game/scriptsbin64/x2ui/eventcenter/eventcenter.alb";
    using var source = new MemoryStream(before);
    using var other = new MemoryStream(new byte[] { 9, 8, 7 });
    if (!test.AddFileFromStream(entry, source, DateTime.UtcNow, DateTime.UtcNow, false, out _) ||
        !test.AddFileFromStream("game/unchanged", other, DateTime.UtcNow, DateTime.UtcNow, false, out _)) throw new IOException("Test setup failed");
    test.ClosePak();
    File.WriteAllBytes(Path.Combine(testRoot, "patch.alb"), changed);
    var manifest = Path.Combine(testRoot, "manifest.json");
    File.WriteAllText(manifest, JsonSerializer.Serialize(new[] { new Patch(entry, Hash(before), Hash(changed), "patch.alb") }));
    args = [archive, manifest, Path.Combine(testRoot, "backup")];
}
if (args.Length != 3) throw new ArgumentException("Usage: AsgardClientPatches [--database|--localization|--splash] <game_pak> <manifest.json> <new-backup-directory>");
if (Process.GetProcessesByName("archeage").Length != 0) throw new IOException("Close the client before patching");
var manifestPath = Path.GetFullPath(args[1]);
var manifestRoot = Path.GetDirectoryName(manifestPath)!;
var entries = JsonSerializer.Deserialize<List<Patch>>(File.ReadAllText(manifestPath)) ?? throw new IOException("Empty manifest");
if (entries.Count == 0 || entries.Select(x => x.Entry).Distinct().Count() != entries.Count) throw new IOException("Empty or duplicate entries");
var backupRoot = Path.GetFullPath(args[2]);
if (Directory.Exists(backupRoot)) throw new IOException("Backup directory already exists");
var pak = new AAPak(args[0]);
if (!pak.isOpen) throw new IOException("Cannot open archive");
var untouched = pak.pakFiles.Values.Where(x => !entries.Any(e => e.Entry == x.name)).ToDictionary(x => x.name, x => (x.offset, x.size));
var originals = new Dictionary<string, byte[]>();
var replacements = new Dictionary<string, byte[]>();
foreach (var patch in entries)
{
    var ui=patch.Entry.StartsWith("game/scriptsbin64/x2ui/", StringComparison.Ordinal) && patch.Entry.EndsWith(".alb", StringComparison.Ordinal);
    var allowed = splashMode ? patch.Entry == "game/ui/login_stage/background/game_grade.dds" :
        localizationMode ? ui || patch.Entry is "game/db/compact.sqlite3" or "game/config/locale_system.cfg" or "game/config64/locale_system.cfg" :
        databaseMode ? patch.Entry == "game/db/compact.sqlite3" : ui;
    if (!allowed) throw new IOException("Entry not allowed in this patch mode");
    var file = pak.pakFiles.Values.Single(x => x.name == patch.Entry);
    using var input = pak.ExportFileAsStream(file);
    using var original = new MemoryStream(); input.CopyTo(original);
    var bytes = original.ToArray();
    if (!Hash(bytes).Equals(patch.OriginalSha256, StringComparison.OrdinalIgnoreCase)) throw new IOException("Original hash differs: " + patch.Entry);
    var replacementPath = Path.GetFullPath(Path.Combine(manifestRoot, patch.File));
    if (!replacementPath.StartsWith(manifestRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("Unsafe patch file");
    var changed = File.ReadAllBytes(replacementPath);
    if (!Hash(changed).Equals(patch.PatchedSha256, StringComparison.OrdinalIgnoreCase)) throw new IOException("Patch hash differs");
    if(splashMode)
    {
        ValidateSplash(bytes);ValidateSplash(changed);
    }
    originals.Add(patch.Entry, bytes); replacements.Add(patch.Entry, changed);
}
pak.ClosePak();
Directory.CreateDirectory(backupRoot);
var reverse = new List<Patch>();
foreach (var patch in entries)
{
    var name = reverse.Count + ".original.alb";
    File.WriteAllBytes(Path.Combine(backupRoot, name), originals[patch.Entry]);
    reverse.Add(new Patch(patch.Entry, patch.PatchedSha256, patch.OriginalSha256, name));
}
File.WriteAllText(Path.Combine(backupRoot, "restore.json"), JsonSerializer.Serialize(reverse, new JsonSerializerOptions { WriteIndented = true }));
pak = new AAPak(args[0], openAsReadOnly: false);
if (!pak.isOpen) throw new IOException("Cannot open archive for update");
foreach (var patch in entries)
{
    using var input = new MemoryStream(replacements[patch.Entry]);
    if (!pak.AddFileFromStream(patch.Entry, input, DateTime.UtcNow, DateTime.UtcNow, false, out _)) throw new IOException("Update failed");
}
pak.ClosePak();
pak = new AAPak(args[0]);
foreach (var patch in entries)
{
    using var input = pak.ExportFileAsStream(pak.pakFiles.Values.Single(x => x.name == patch.Entry));
    if (!Convert.ToHexString(SHA256.HashData(input)).Equals(patch.PatchedSha256, StringComparison.OrdinalIgnoreCase)) throw new IOException("Readback mismatch");
}
var after = pak.pakFiles.Values.Where(x => !entries.Any(e => e.Entry == x.name)).ToDictionary(x => x.name, x => (x.offset, x.size));
if (untouched.Count != after.Count || untouched.Any(x => !after.TryGetValue(x.Key, out var value) || x.Value != value)) throw new IOException("Unrelated archive entries changed");
pak.ClosePak();
Console.WriteLine($"Patched {entries.Count} archive entries; all other offsets and sizes unchanged. Originals and restore manifest: {backupRoot}");
static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
static void ValidateSplash(byte[] bytes)
{
    // The matching client uses legacy BC1/DXT1 at 1920x1200 with eleven mips.
    if(bytes.Length != 1536576 || !bytes.AsSpan(0,4).SequenceEqual("DDS "u8) ||
        BitConverter.ToUInt32(bytes,4)!=124 || BitConverter.ToUInt32(bytes,12)!=1200 ||
        BitConverter.ToUInt32(bytes,16)!=1920 || BitConverter.ToUInt32(bytes,28)!=11 ||
        !bytes.AsSpan(84,4).SequenceEqual("DXT1"u8)) throw new IOException("Unsupported splash texture format");
}
internal sealed record Patch(string Entry, string OriginalSha256, string PatchedSha256, string File);
