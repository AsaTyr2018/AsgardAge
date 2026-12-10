using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace AsgardLauncher;

internal sealed class UpdateClient : IDisposable
{
    private readonly HttpClient _http;
    private string? _downloadPin;
    internal UpdateClient(HttpClient client)=>_http=client;
    internal void AuthorizeDownloads(string pin)=>_downloadPin=pin;
    internal UpdateClient()
    {
        var url=ServerProfile.Current.Updates;
        if(url.Scheme!="https"||url.UserInfo.Length!=0||url.Query.Length!=0||url.Fragment.Length!=0||!url.AbsolutePath.EndsWith('/'))throw new InvalidDataException("Updates require an HTTPS directory URL.");
        var handler=new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false};
        handler.ServerCertificateCustomValidationCallback=(_,certificate,chain,errors)=>
        {
            if(certificate is null||(errors&(SslPolicyErrors.RemoteCertificateNameMismatch|SslPolicyErrors.RemoteCertificateNotAvailable))!=0)return false;
            if(errors==SslPolicyErrors.None)return true;
            var ca=ServerProfile.Current.RootCertificate;if(string.IsNullOrEmpty(ca)||!File.Exists(ca))return false;
            using var root=X509Certificate2.CreateFromPemFile(ca);using var validation=new X509Chain();
            validation.ChainPolicy.TrustMode=X509ChainTrustMode.CustomRootTrust;validation.ChainPolicy.CustomTrustStore.Add(root);validation.ChainPolicy.RevocationMode=X509RevocationMode.NoCheck;
            validation.ChainPolicy.ApplicationPolicy.Add(new System.Security.Cryptography.Oid("1.3.6.1.5.5.7.3.1"));
            if(chain is not null)foreach(var entry in chain.ChainElements.Cast<X509ChainElement>().Skip(1))validation.ChainPolicy.ExtraStore.Add(entry.Certificate);
            return validation.Build(certificate);
        };
        _http=new(handler){BaseAddress=url,Timeout=Timeout.InfiniteTimeSpan};
    }
    internal async Task<UpdateCatalog> Check(CancellationToken ct)
    {
        return UpdateProtocol.Verify(await Document("channels/test/manifest.json",ct),DateTimeOffset.UtcNow);
    }
    internal async Task<byte[]> Document(string path,CancellationToken ct)
    {
        if(!UpdateProtocol.SafePath(path))throw new InvalidDataException("Unsafe manifest path.");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var response=await _http.GetAsync(path,HttpCompletionOption.ResponseHeadersRead,timeout.Token);response.EnsureSuccessStatusCode();
        if(response.Content.Headers.ContentLength>1024*1024)throw new InvalidDataException("Update manifest too large.");
        await using var stream=await response.Content.ReadAsStreamAsync(timeout.Token);using var body=new MemoryStream();var buffer=new byte[16384];int read;
        while((read=await stream.ReadAsync(buffer,timeout.Token))>0){if(body.Length+read>1024*1024)throw new InvalidDataException("Update manifest too large.");body.Write(buffer,0,read);}
        return body.ToArray();
    }
    internal static string? InstalledClient(string gamePath)
    {
        var bin=Path.GetDirectoryName(Path.GetFullPath(gamePath));if(bin is null)return null;
        var root=Path.GetDirectoryName(bin);if(root is null)return null;
        var marker=Path.Combine(root,"asgard-client-version.json");
        if(!File.Exists(marker))return null;
        try{using var doc=JsonDocument.Parse(File.ReadAllText(marker));var version=doc.RootElement.GetProperty("Version").GetString();return version is null?null:UpdateProtocol.Version(version).ToString();}
        catch(Exception ex) when(ex is IOException or JsonException or KeyNotFoundException or InvalidDataException){return null;}
    }
    internal async Task<string> Download(UpdateComponent component,IProgress<(long Current,long Total)> progress,CancellationToken ct)
    {
        var package=component.Package??throw new InvalidOperationException("No downloadable package is published.");
        if(!UpdateProtocol.SafePath(package.Path))throw new InvalidDataException("Unsafe package path.");
        var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Asgard","Companion","Updates",component.Id+"-"+UpdateProtocol.Version(component.Version));Directory.CreateDirectory(folder);
        return await DownloadPackage(package,folder,progress,ct);
    }
    internal async Task<string> DownloadPackage(UpdatePackage package,string folder,IProgress<(long Current,long Total)> progress,CancellationToken ct,HttpClient? transport=null,Uri? source=null)
    {
        if(!UpdateProtocol.SafePath(package.Path))throw new InvalidDataException("Unsafe package path.");
        Directory.CreateDirectory(folder);
        var target=Path.Combine(folder,Path.GetFileName(package.Path));var partial=target+".partial";
        static async Task<string> Hash(string path,CancellationToken token){await using var s=File.OpenRead(path);return Convert.ToHexString(await SHA256.HashDataAsync(s,token));}
        if(File.Exists(target)&&new FileInfo(target).Length==package.Size&&string.Equals(await Hash(target,ct),package.Sha256,StringComparison.OrdinalIgnoreCase))return target;
        var offset=File.Exists(partial)?new FileInfo(partial).Length:0;
        if(offset>package.Size){File.Delete(partial);offset=0;}
        if(offset==package.Size)
        {
            if(string.Equals(await Hash(partial,ct),package.Sha256,StringComparison.OrdinalIgnoreCase)){File.Move(partial,target,true);return target;}
            File.Delete(partial);offset=0;
        }
        var drive=new DriveInfo(Path.GetPathRoot(folder)!);if(drive.AvailableFreeSpace<package.Size-offset+1024*1024)throw new IOException("Not enough disk space for the update.");
        using var request=new HttpRequestMessage(HttpMethod.Get,source is null?new Uri(package.Path,UriKind.Relative):source);if(offset>0)request.Headers.Range=new(offset,null);
        if(_downloadPin is not null&&transport is null)request.Headers.TryAddWithoutValidation("X-Asgard-Download-Pin",_downloadPin);
        using var headersTimeout=CancellationTokenSource.CreateLinkedTokenSource(ct);headersTimeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var response=await (transport??_http).SendAsync(request,HttpCompletionOption.ResponseHeadersRead,headersTimeout.Token);headersTimeout.CancelAfter(Timeout.InfiniteTimeSpan);
        response.EnsureSuccessStatusCode();
        if(response.Content.Headers.ContentType?.MediaType is "text/html" or "application/xhtml+xml")throw new IOException("The download provider returned a web page instead of the client archive.");
        if(offset>0&&response.StatusCode==HttpStatusCode.OK)offset=0;
        if(response.StatusCode==HttpStatusCode.PartialContent)
        {var range=response.Content.Headers.ContentRange;if(range?.From!=offset||range.Length!=package.Size)throw new InvalidDataException("Invalid resumed download range.");}
        else if(response.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException("Unsupported download response.");
        await using(var stream=await response.Content.ReadAsStreamAsync(ct))
        await using(var file=new FileStream(partial,offset==0?FileMode.Create:FileMode.Append,FileAccess.Write,FileShare.None,65536,true))
        {
            var total=offset;var buffer=new byte[65536];int read;progress.Report((total,package.Size));var lastReport=Environment.TickCount64;
            while((read=await stream.ReadAsync(buffer,ct))>0)
            {if(total+read>package.Size)throw new InvalidDataException("Download exceeds signed package size.");await file.WriteAsync(buffer.AsMemory(0,read),ct);total+=read;if(Environment.TickCount64-lastReport>=150||total==package.Size){lastReport=Environment.TickCount64;progress.Report((total,package.Size));}}
            if(total!=package.Size)throw new IOException("Download incomplete; try again to resume.");
        }
        if(!string.Equals(await Hash(partial,ct),package.Sha256,StringComparison.OrdinalIgnoreCase)){File.Delete(partial);throw new InvalidDataException("Downloaded package hash is invalid.");}
        File.Move(partial,target,true);return target;
    }
    public void Dispose()=>_http.Dispose();
}
