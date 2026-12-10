using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using AAEmu.Commons.Utils.AAPak;

internal static class NativeIntroMedia
{
    private const string Entry="game/objects/machinima/avi/asgardage_intro_v1.avi";
    internal static void Run(string[] args)
    {
        var remove=args[0]=="--remove-intro-media";
        if(args.Length!=(remove?3:5))throw new ArgumentException("--intro-media <pak> <avi> <sha256> <new-journal> | --remove-intro-media <pak> <journal>");
        if(Process.GetProcessesByName("archeage").Length!=0)throw new IOException("Close the game before patching");
        var journal=Path.GetFullPath(remove?args[2]:args[4]);
        var saved=remove?JsonSerializer.Deserialize<MediaJournal>(File.ReadAllText(journal)):null;
        if(remove&&saved?.Entry!=Entry)throw new IOException("Unexpected media journal entry");
        var expected=remove?saved!.Sha256:args[3];
        if(expected.Length!=64||expected.Any(c=>!Uri.IsHexDigit(c)))throw new IOException("Invalid media hash");
        byte[]? media=null;
        if(!remove)
        {
            if(File.Exists(journal))throw new IOException("Journal already exists");
            media=File.ReadAllBytes(args[2]);
            if(media.Length is <12 or >100_000_000||!media.AsSpan(0,4).SequenceEqual("RIFF"u8)||!media.AsSpan(8,4).SequenceEqual("AVI "u8)||!Hash(media).Equals(expected,StringComparison.OrdinalIgnoreCase))throw new IOException("Reviewed AVI hash/header mismatch");
        }
        var pak=new AAPak(args[1]);if(!pak.isOpen)throw new IOException("Cannot open archive");
        var before=pak.pakFiles.Values.Where(x=>x.name!=Entry).ToDictionary(x=>x.name,x=>(x.offset,x.size));
        var existing=pak.pakFiles.Values.SingleOrDefault(x=>x.name==Entry);
        if(remove)
        {
            if(existing is null)throw new IOException("Native intro not present");
            using var stream=pak.ExportFileAsStream(existing);
            if(!Convert.ToHexString(SHA256.HashData(stream)).Equals(expected,StringComparison.OrdinalIgnoreCase))throw new IOException("Installed intro changed; refusing removal");
        }
        else if(existing is not null)throw new IOException("Native intro entry already exists");
        pak.ClosePak();
        if(!remove)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(journal)!);
            File.WriteAllText(journal,JsonSerializer.Serialize(new MediaJournal(Entry,expected),new JsonSerializerOptions{WriteIndented=true}));
        }
        pak=new AAPak(args[1],openAsReadOnly:false);if(!pak.isOpen)throw new IOException("Cannot update archive");
        try
        {
            if(remove){if(!pak.DeleteFile(Entry))throw new IOException("Removal failed");}
            else{using var stream=new MemoryStream(media!);if(!pak.AddFileFromStream(Entry,stream,DateTime.UtcNow,DateTime.UtcNow,false,out _))throw new IOException("Media installation failed");}
        }
        finally{pak.ClosePak();}
        pak=new AAPak(args[1]);if(!pak.isOpen)throw new IOException("Cannot verify archive");
        try
        {
            if(remove){if(pak.pakFiles.ContainsKey(Entry))throw new IOException("Removal readback failed");}
            else{using var stream=pak.ExportFileAsStream(pak.pakFiles.Values.Single(x=>x.name==Entry));if(!Convert.ToHexString(SHA256.HashData(stream)).Equals(expected,StringComparison.OrdinalIgnoreCase))throw new IOException("Media readback failed");}
            var after=pak.pakFiles.Values.Where(x=>x.name!=Entry).ToDictionary(x=>x.name,x=>(x.offset,x.size));
            if(before.Count!=after.Count||before.Any(x=>!after.TryGetValue(x.Key,out var value)||value!=x.Value))throw new IOException("Unrelated entries changed");
        }
        finally{pak.ClosePak();}
        Console.WriteLine(JsonSerializer.Serialize(new{nativeMediaInstalled=!remove,nativeMediaRemoved=remove,unrelatedEntriesUnchanged=true}));
    }
    private static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    private sealed record MediaJournal(string Entry,string Sha256);
}
