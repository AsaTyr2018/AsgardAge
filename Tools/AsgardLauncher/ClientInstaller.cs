using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using AAEmu.Commons.Utils.AAPak;

namespace AsgardLauncher;

internal sealed record InstallProgress(string Phase,long Current=0,long Total=0);

/// <summary>Installs only into a new directory. Existing games and imported archives are never modified.</summary>
internal sealed class ClientInstaller(UpdateClient updates)
{
    private sealed record Journal(string Target,string ArchiveSha256,string OverlaySha256);
    internal async Task<string> Install(ClientInstallCatalog catalog,string destination,string? importedArchive,IProgress<InstallProgress> progress,CancellationToken ct)
    {
        if(Process.GetProcessesByName("archeage").Length!=0)throw new IOException("Close ArcheAge before installing a client.");
        var target=Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));ClientInstallProtocol.NoLinks(target);
        if(Path.GetDirectoryName(target) is not {} parent||target==Path.GetPathRoot(target)||
           (Directory.Exists(target)&&Directory.EnumerateFileSystemEntries(target).Any())||File.Exists(target))
            throw new IOException("Choose a new or empty installation folder. Existing game files are preserved.");
        Directory.CreateDirectory(parent);
        var staging=target+".asgard-install";ClientInstallProtocol.NoLinks(staging);
        var journal=new Journal(target,catalog.Archive.Sha256,catalog.Overlay.Sha256);
        var journalFile=Path.Combine(staging,"install.json");
        if(Directory.Exists(staging))
        {
            if(!File.Exists(journalFile)||JsonSerializer.Deserialize<Journal>(File.ReadAllText(journalFile))!=journal)
                throw new IOException("An unrelated installation folder already exists. Choose another destination.");
        }
        else{Directory.CreateDirectory(staging);File.WriteAllText(journalFile,JsonSerializer.Serialize(journal));}
        // Exclusive handle prevents two companions from using the same download/staging directory.
        await using var installLock=new FileStream(Path.Combine(staging,"install.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var cache=Path.Combine(staging,"downloads");Directory.CreateDirectory(cache);
        var clientRoot=Path.Combine(staging,"client");ClientInstallProtocol.NoLinks(clientRoot);
        long existing=Directory.Exists(clientRoot)?Directory.EnumerateFiles(clientRoot,"*",SearchOption.AllDirectories).Sum(p=>new FileInfo(p).Length):0;
        var archiveRemaining=importedArchive is null?Math.Max(0,catalog.Archive.Size-(File.Exists(Path.Combine(cache,Path.GetFileName(catalog.Archive.Path)+".partial"))?new FileInfo(Path.Combine(cache,Path.GetFileName(catalog.Archive.Path)+".partial")).Length:0)):0;
        var required=checked(Math.Max(0,catalog.UnpackedBytes-existing)+archiveRemaining+8L*1024*1024*1024);
        if(new DriveInfo(Path.GetPathRoot(target)!).AvailableFreeSpace<required)
            throw new IOException($"Not enough disk space. Installation needs approximately {required/1073741824d:F1} GiB more on the destination drive.");
        async Task<string> Download(UpdatePackage p,string phase)
        {
            progress.Report(new(phase));
            var transfer=new DownloadProgress(x=>progress.Report(new(phase,x.Current,x.Total)));
            if(p==catalog.Archive&&catalog.GoogleDriveFileId is {} driveId)
            {
                try
                {
                    using var google=GoogleDriveSource.Transport();var url=await GoogleDriveSource.Resolve(google,driveId,ct);
                    return await updates.DownloadPackage(p,cache,transfer,ct,google,url);
                }
                catch(Exception ex) when((ex is IOException or HttpRequestException or OperationCanceledException)&&!ct.IsCancellationRequested)
                {progress.Report(new("Google Drive is unavailable. Continuing from AsgardAge."));}
            }
            return await updates.DownloadPackage(p,cache,transfer,ct);
        }
        string archive;
        if(importedArchive is null)archive=await Download(catalog.Archive,"Downloading the game client");
        else
        {
            archive=Path.GetFullPath(importedArchive);
            progress.Report(new("Verifying the existing archive"));
            if(new FileInfo(archive).Length!=catalog.Archive.Size||!string.Equals(await FileHash(archive,ct),catalog.Archive.Sha256,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("This archive does not match the supported client. It has not been changed.");
        }
        var extractor=await Download(catalog.Extractor,"Downloading extraction tools");
        var overlay=await Download(catalog.Overlay,"Downloading AsgardAge customizations");
        var tools=Path.Combine(staging,"tools");var payload=Path.Combine(staging,"overlay");
        await Task.Run(()=>ExtractZip(extractor,tools,32L*1024*1024,ct),ct);
        await Task.Run(()=>ExtractZip(overlay,payload,4L*1024*1024*1024,ct),ct);
        progress.Report(new("Extracting the game client"));
        Directory.CreateDirectory(clientRoot);
        await ExtractSevenZip(ClientInstallProtocol.Inside(tools,"7z.exe"),archive,clientRoot,ct);
        ct.ThrowIfCancellationRequested();
        var executable=ClientInstallProtocol.Inside(clientRoot,"Bin64/archeage.exe");
        if(!string.Equals(await FileHash(executable,ct),catalog.ExecutableSha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("The extracted game executable is not the supported version.");
        progress.Report(new("Applying AsgardAge customizations"));
        await Task.Run(()=>ApplyOverlay(clientRoot,payload,ct),ct);
        // User Documents are deliberately untouched until the user actually starts the game.
        File.WriteAllText(ClientInstallProtocol.Inside(clientRoot,"asgard-client-version.json"),JsonSerializer.Serialize(new{Version=catalog.Version,BaseRevision="10.0.2.13-r575",InstalledAt=DateTimeOffset.UtcNow}));
        ct.ThrowIfCancellationRequested();ClientInstallProtocol.NoLinks(target);
        if(Directory.Exists(target))Directory.Delete(target,false); // Succeeds only if still empty.
        Directory.Move(clientRoot,target); // Same-volume atomic publication of a complete client.
        progress.Report(new("Installation complete"));
        // Only files created inside the owned installer staging directory are removed.
        installLock.Close();Directory.Delete(staging,true);
        return Path.Combine(target,"Bin64","archeage.exe");
    }
    private sealed class DownloadProgress(Action<(long Current,long Total)> action) : IProgress<(long Current,long Total)>{public void Report((long Current,long Total) value)=>action(value);}
    internal static async Task<string> FileHash(string file,CancellationToken ct)
    {await using var s=File.OpenRead(file);return Convert.ToHexString(await SHA256.HashDataAsync(s,ct));}
    internal static void ExtractZip(string archive,string destination,long limit,CancellationToken ct)
    {
        ClientInstallProtocol.NoLinks(destination);Directory.CreateDirectory(destination);
        using var zip=ZipFile.OpenRead(archive);long total=0;
        if(zip.Entries.Count>8192)throw new InvalidDataException("Too many package entries.");
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var entry in zip.Entries)
        {
            ct.ThrowIfCancellationRequested();var name=entry.FullName;
            if(name.EndsWith('/')){_ = ClientInstallProtocol.Inside(destination,name.TrimEnd('/'));continue;}
            var path=ClientInstallProtocol.Inside(destination,name);
            if(!names.Add(name)||((entry.ExternalAttributes>>16)&0xf000)==0xa000||(entry.ExternalAttributes&0x400)!=0||entry.Length<0||checked(total+=entry.Length)>limit)
                throw new InvalidDataException("Invalid or oversized package entry.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var input=entry.Open();using var output=new FileStream(path,FileMode.Create,FileAccess.Write,FileShare.None);
            var buffer=new byte[65536];long written=0;int read;
            while((read=input.Read(buffer))>0){ct.ThrowIfCancellationRequested();written+=read;if(written>entry.Length)throw new InvalidDataException("Package entry exceeds its declared size.");output.Write(buffer,0,read);}
            if(written!=entry.Length)throw new InvalidDataException("Incomplete package entry.");
        }
    }
    private static async Task ExtractSevenZip(string tool,string archive,string destination,CancellationToken ct)
    {
        var start=new ProcessStartInfo(tool){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(tool)};
        foreach(var a in new[]{"x","-y","-aoa","-bso0","-bsp0","-bse2","-o"+destination,"--",archive})start.ArgumentList.Add(a);
        using var p=Process.Start(start)??throw new IOException("Could not start the archive extractor.");
        // Drain output without accumulating unbounded process logs.
        var stdout=p.StandardOutput.BaseStream.CopyToAsync(Stream.Null);var stderr=p.StandardError.BaseStream.CopyToAsync(Stream.Null);
        try{await p.WaitForExitAsync(ct);await Task.WhenAll(stdout,stderr);if(p.ExitCode!=0)throw new IOException("Client extraction failed. Check free disk space and try again; the verified download is retained.");}
        catch(OperationCanceledException){if(!p.HasExited)p.Kill(true);await p.WaitForExitAsync(CancellationToken.None);await Task.WhenAll(stdout,stderr);throw;}
    }
    internal static void ApplyOverlay(string clientRoot,string payload,CancellationToken ct)
    {
        var manifest=ClientInstallProtocol.ReadOverlay(ClientInstallProtocol.Inside(payload,"overlay.json"));
        var pakPath=ClientInstallProtocol.Inside(clientRoot,"game_pak");
        if(new FileInfo(pakPath).Length!=manifest.PakSize)throw new InvalidDataException("Unsupported base client archive.");
        var pak=new AAPak(pakPath);
        try
        {
            if(!pak.isOpen||!Convert.ToHexString(SHA256.HashData(pak._header.FAT.ToArray())).Equals(manifest.PakIndexSha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Base archive index differs from the supported client.");
            foreach(var e in manifest.PakEntries)
            {
                ct.ThrowIfCancellationRequested();VerifyPayload(e);
                if(e.OriginalHash.Length==0){if(pak.pakFiles.ContainsKey(e.Target))throw new InvalidDataException("Unexpected existing client entry.");continue;}
                if(!pak.pakFiles.TryGetValue(e.Target,out var file))throw new InvalidDataException("Missing base client entry.");
                using var input=pak.ExportFileAsStream(file);
                if(!Convert.ToHexString(MD5.HashData(input)).Equals(e.OriginalHash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Base client entry differs from the supported client.");
            }
            foreach(var e in manifest.Files)
            {
                ct.ThrowIfCancellationRequested();VerifyPayload(e);
                using var f=File.OpenRead(ClientInstallProtocol.Inside(clientRoot,e.Target));
                if(!Convert.ToHexString(SHA256.HashData(f)).Equals(e.OriginalHash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Base client binary differs from the supported client.");
            }
        }
        finally{pak.ClosePak();}
        pak=new AAPak(pakPath,openAsReadOnly:false);
        try
        {
            if(!pak.isOpen)throw new IOException("Cannot open the staged client archive for patching.");
            foreach(var e in manifest.PakEntries)
            {
                ct.ThrowIfCancellationRequested();using var input=File.OpenRead(ClientInstallProtocol.Inside(payload,e.File));
                if(!pak.AddFileFromStream(e.Target,input,DateTime.UtcNow,DateTime.UtcNow,false,out _))throw new IOException("Client archive patch failed.");
            }
        }
        finally{pak.ClosePak();}
        pak=new AAPak(pakPath);
        try
        {
            if(!pak.isOpen)throw new IOException("Cannot verify the patched client archive.");
            foreach(var e in manifest.PakEntries)
            {ct.ThrowIfCancellationRequested();using var input=pak.ExportFileAsStream(pak.pakFiles[e.Target]);if(!Convert.ToHexString(SHA256.HashData(input)).Equals(e.Sha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Patched client verification failed.");}
        }
        finally{pak.ClosePak();}
        foreach(var e in manifest.Files){ct.ThrowIfCancellationRequested();File.Copy(ClientInstallProtocol.Inside(payload,e.File),ClientInstallProtocol.Inside(clientRoot,e.Target),true);}
        void VerifyPayload(ClientOverlayEntry e)
        {using var f=File.OpenRead(ClientInstallProtocol.Inside(payload,e.File));if(!Convert.ToHexString(SHA256.HashData(f)).Equals(e.Sha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Client customization hash is invalid.");}
    }
}
