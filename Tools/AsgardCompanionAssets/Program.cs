using System.Text.Json;
using AAEmu.Commons.Utils.AAPak;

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
}
pak.ClosePak();Console.WriteLine($"Extracted {count} map textures.");
