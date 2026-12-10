using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace AsgardLauncher;

internal static class GoogleDriveDiagnostics
{
    internal static async Task Check(string reportFile)
    {
        using var lifetime=new CancellationTokenSource(TimeSpan.FromSeconds(90));using var updates=new UpdateClient();
        var catalog=ClientInstallProtocol.Verify(await updates.Document("channels/test/client-install.json",lifetime.Token),DateTimeOffset.UtcNow);
        if(catalog.GoogleDriveFileId is not {} id)throw new IOException("No Google Drive source is published yet.");
        using var http=GoogleDriveSource.Transport();var uri=await GoogleDriveSource.Resolve(http,id,lifetime.Token);
        using var request=new HttpRequestMessage(HttpMethod.Get,uri);request.Headers.Range=new(0,1048575);
        using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,lifetime.Token);
        if(response.StatusCode!=HttpStatusCode.PartialContent||response.Content.Headers.ContentRange?.From!=0||response.Content.Headers.ContentRange?.Length!=catalog.Archive.Size)throw new IOException("Google Drive did not provide the expected resumable file.");
        await using var stream=await response.Content.ReadAsStreamAsync(lifetime.Token);using var body=new MemoryStream();var buffer=new byte[65536];int read;
        while((read=await stream.ReadAsync(buffer,lifetime.Token))>0){if(body.Length+read>1048576)throw new IOException("Google Drive returned too much data.");body.Write(buffer,0,read);}
        var bytes=body.ToArray();if(bytes.Length!=1048576||!bytes.AsSpan(0,6).SequenceEqual(new byte[]{0x37,0x7a,0xbc,0xaf,0x27,0x1c}))throw new IOException("Google Drive did not return the expected archive format.");
        File.WriteAllText(reportFile,JsonSerializer.Serialize(new{passed=true,anonymous=true,fileId=id,resolvedHost=uri.Host,rangeBytes=bytes.Length,totalSize=catalog.Archive.Size,prefixSha256=Convert.ToHexString(SHA256.HashData(bytes))}));
    }
}
