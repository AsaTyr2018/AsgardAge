using System.Text.Json;
using AAEmu.Commons.Utils.AAPak;

if (args.Length == 4 && args[0] == "--icons")
{
    var iconManifest = JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(args[2]))!;
    var iconRoot = Path.GetFullPath(args[3]);
    if (Directory.Exists(iconRoot)) throw new IOException("Output already exists");
    Directory.CreateDirectory(iconRoot);
    var archive = new AAPak(args[1]);
    if (!archive.isOpen) throw new IOException("Cannot open archive");
    var files = archive.pakFiles.Values.ToDictionary(x=>x.name,StringComparer.OrdinalIgnoreCase);
    var extracted=0;
    foreach(var (id,name) in iconManifest)
    {
        if(!uint.TryParse(id,out _) || !name.StartsWith("game/ui/icon/",StringComparison.Ordinal) || !name.EndsWith(".dds",StringComparison.OrdinalIgnoreCase))
            throw new IOException("Invalid icon manifest entry");
        if(!files.TryGetValue(name,out var file))continue;
        using var source=archive.ExportFileAsStream(file);
        using var target=File.Create(Path.Combine(iconRoot,id+".dds"));source.CopyTo(target);extracted++;
    }
    archive.ClosePak();Console.WriteLine($"Extracted {extracted}/{iconManifest.Count} native item icons.");return;
}

if (args.Length == 4 && args[0] == "--inventory")
{
    var source = new AAPak(args[1]);
    if (!source.isOpen) throw new IOException("Cannot open archive");
    var pattern = new System.Text.RegularExpressions.Regex(args[2],System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    var entries=source.pakFiles.Values.Where(x=>pattern.IsMatch(x.name)).Select(x=>new {x.name,x.size}).ToArray();
    File.WriteAllText(args[3],JsonSerializer.Serialize(entries));source.ClosePak();
    Console.WriteLine($"Indexed {entries.Length} matching entries.");return;
}

if (args.Length != 3) throw new ArgumentException("Usage: AsgardCompanionAssets game_pak manifest.json new-output-directory");
var root = Path.GetFullPath(args[2]);
if (Directory.Exists(root)) throw new IOException("Output already exists");
Directory.CreateDirectory(root);
var pak = new AAPak(args[0]);
if (!pak.isOpen) throw new IOException("Cannot open client archive");
var manifest = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(args[1]));
var count = 0;
foreach (var map in manifest.GetProperty("Maps").EnumerateArray())
{
    var key = map.GetProperty("Key").GetString();
    if (string.IsNullOrEmpty(key) || key.Any(c => !char.IsAsciiLetterOrDigit(c))) throw new IOException("Invalid map key");
    var folder = map.GetProperty("Folder").GetString();
    var prefix = "game/ui/map/map_resources/" + folder + "/";
    var file = pak.pakFiles.Values.FirstOrDefault(x => x.name == prefix + "en_us/world.dds") ??
        pak.pakFiles.Values.FirstOrDefault(x => x.name == prefix + "world.dds");
    if (file is null) continue;
    using var source = pak.ExportFileAsStream(file);
    using var target = File.Create(Path.Combine(root, key + ".dds"));source.CopyTo(target);count++;
    // The dedicated road layer is navigation data, not inferred/generated artwork.
    if (key.StartsWith('z') || key.StartsWith('s') && folder.Contains("_city"))
    {
        var roads=pak.pakFiles.Values.FirstOrDefault(x=>x.name==prefix+"road_100.dds");
        if(roads is not null){using var road=pak.ExportFileAsStream(roads);using var output=File.Create(Path.Combine(root,"roads-"+key+".dds"));road.CopyTo(output);}
    }
}
pak.ClosePak();Console.WriteLine($"Extracted {count} map textures.");
