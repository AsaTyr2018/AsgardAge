using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using AAEmu.Commons.Utils.AAPak;

namespace AsgardLauncher;

internal static class ClientInstallDiagnostics
{
    private sealed class FilesHandler(Dictionary<string,byte[]> files) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            var name=request.RequestUri!.AbsolutePath.TrimStart('/');var bytes=files[name];var offset=(int)(request.Headers.Range?.Ranges.Single().From??0);
            var response=new HttpResponseMessage(offset==0?HttpStatusCode.OK:HttpStatusCode.PartialContent){Content=new ByteArrayContent(bytes[offset..])};
            if(offset>0)response.Content.Headers.ContentRange=new(offset,bytes.Length-1,bytes.Length);
            return Task.FromResult(response);
        }
    }
    internal static async Task Run(string reportFile)
    {
        var root=Path.Combine(Path.GetTempPath(),"asgard-install-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try
        {
            var sevenZip=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"7-Zip","7z.exe");
            if(!File.Exists(sevenZip))throw new IOException("7-Zip must be installed on the test runner.");
            var fixture=Path.Combine(root,"fixture");Directory.CreateDirectory(Path.Combine(fixture,"Bin64"));
            File.WriteAllBytes(Path.Combine(fixture,"Bin64","archeage.exe"),[77,90,1,2,3]);
            var pakPath=Path.Combine(fixture,"game_pak");var pak=new AAPak(pakPath,openAsReadOnly:false,createAsNewPak:true);
            using(var a=new MemoryStream(new byte[]{1,2,3}))using(var b=new MemoryStream(new byte[]{4,5,6}))
            {pak.AddFileFromStream("game/test.bin",a,DateTime.UtcNow,DateTime.UtcNow,false,out _);pak.AddFileFromStream("game/unchanged",b,DateTime.UtcNow,DateTime.UtcNow,false,out _);}pak.ClosePak();
            pak=new AAPak(pakPath);var indexHash=Convert.ToHexString(SHA256.HashData(pak._header.FAT.ToArray()));pak.ClosePak();
            var baseArchive=Path.Combine(root,"base.7z");var start=new ProcessStartInfo(sevenZip){WorkingDirectory=fixture,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
            foreach(var a in new[]{"a","-t7z","-bso0",baseArchive,"Bin64","game_pak"})start.ArgumentList.Add(a);
            using(var p=Process.Start(start)!){await p.StandardOutput.ReadToEndAsync();await p.WaitForExitAsync();if(p.ExitCode!=0)throw new IOException("Fixture compression failed.");}
            var overlay=Path.Combine(root,"overlay.zip");var changed=new byte[]{7,8,9};
            using(var z=ZipFile.Open(overlay,ZipArchiveMode.Create))
            {
                using(var s=z.CreateEntry("payload/0.bin").Open())s.Write(changed);
                var spec=new ClientOverlay(1,new FileInfo(pakPath).Length,indexHash,[new("game/test.bin",Convert.ToHexString(MD5.HashData(new byte[]{1,2,3})),Convert.ToHexString(SHA256.HashData(changed)),"payload/0.bin")],[]);
                using var j=z.CreateEntry("overlay.json").Open();JsonSerializer.Serialize(j,spec);
            }
            var extractor=Path.Combine(root,"extractor.zip");using(var z=ZipFile.Open(extractor,ZipArchiveMode.Create))
            {z.CreateEntryFromFile(sevenZip,"7z.exe");z.CreateEntryFromFile(Path.ChangeExtension(sevenZip,"dll"),"7z.dll");}
            UpdatePackage Package(string file,string kind="zip")=>new("releases/"+Path.GetFileName(file),new FileInfo(file).Length,Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))),kind);
            var catalog=new ClientInstallCatalog(1,"0.9.0",DateTimeOffset.UtcNow,DateTimeOffset.UtcNow.AddDays(1),Package(baseArchive,"7z"),65536,Package(overlay),Package(extractor),Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(fixture,"Bin64","archeage.exe")))));
            var files=new Dictionary<string,byte[]>{{catalog.Archive.Path,File.ReadAllBytes(baseArchive)},{catalog.Overlay.Path,File.ReadAllBytes(overlay)},{catalog.Extractor.Path,File.ReadAllBytes(extractor)}};
            using var updates=new UpdateClient(new HttpClient(new FilesHandler(files)){BaseAddress=new("https://test.invalid/")});var installer=new ClientInstaller(updates);var stages=new List<string>();
            // Synchronous progress avoids cross-thread callbacks in this headless diagnostic.
            var progress=new InlineProgress(p=>stages.Add(p.Phase));var destination=Path.Combine(root,"installed");
            var executable=await installer.Install(catalog,destination,null,progress,CancellationToken.None);
            if(!File.Exists(executable)||UpdateClient.InstalledClient(executable)!="0.9.0.0"||Directory.Exists(destination+".asgard-install"))throw new IOException("Installation did not publish a complete client.");
            pak=new AAPak(Path.Combine(destination,"game_pak"));
            using(var s=pak.ExportFileAsStream(pak.pakFiles["game/test.bin"]))if(!SHA256.HashData(s).SequenceEqual(SHA256.HashData(changed)))throw new IOException("Patched readback differs.");
            using(var s=pak.ExportFileAsStream(pak.pakFiles["game/unchanged"]))if(!SHA256.HashData(s).SequenceEqual(SHA256.HashData(new byte[]{4,5,6})))throw new IOException("Unrelated archive data changed.");pak.ClosePak();
            var sentinel=Path.Combine(destination,"sentinel");File.WriteAllText(sentinel,"preserve");
            try{await installer.Install(catalog,destination,null,progress,CancellationToken.None);throw new InvalidOperationException("Existing installation was accepted for overwrite.");}catch(IOException){}
            if(File.ReadAllText(sentinel)!="preserve")throw new IOException("Existing files changed.");
            var imported=Path.Combine(root,"imported");await installer.Install(catalog,imported,baseArchive,progress,CancellationToken.None);
            if(!File.Exists(baseArchive))throw new IOException("Imported archive was deleted.");
            var bad=Path.Combine(root,"bad.zip");using(var z=ZipFile.Open(bad,ZipArchiveMode.Create))using(var s=z.CreateEntry("../escape").Open())s.WriteByte(1);
            try{ClientInstaller.ExtractZip(bad,Path.Combine(root,"unsafe"),1024,CancellationToken.None);throw new InvalidOperationException("ZIP traversal was accepted.");}catch(InvalidDataException){}
            File.WriteAllText(reportFile,JsonSerializer.Serialize(new{passed=true,downloadInstall=true,archiveImport=true,overlayReadback=true,unrelatedEntriesPreserved=true,existingFilesPreserved=true,traversalRejected=true,stages=stages.Distinct().ToArray()}));
        }
        finally{Directory.Delete(root,true);}
    }
    private sealed class InlineProgress(Action<InstallProgress> action) : IProgress<InstallProgress>{public void Report(InstallProgress value)=>action(value);}
}
