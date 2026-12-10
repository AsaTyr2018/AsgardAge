using System.Net;
using System.Text.RegularExpressions;

namespace AsgardLauncher;

/// <summary>Anonymous public-file downloads only. No account tokens, launcher PINs or credentials leave the update service.</summary>
internal static class GoogleDriveSource
{
    internal static bool Allowed(Uri uri)=>uri.IsAbsoluteUri&&uri.Scheme=="https"&&uri.Port==443&&uri.UserInfo.Length==0&&uri.Fragment.Length==0&&
        (uri.Host is "drive.google.com" or "drive.usercontent.google.com" or "googleusercontent.com"||uri.Host.EndsWith(".googleusercontent.com",StringComparison.OrdinalIgnoreCase));
    private static Dictionary<string,string> Attributes(string tag)=>Regex.Matches(tag,"([a-zA-Z0-9_-]+)\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)')",RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1)).Cast<Match>()
        .GroupBy(m=>m.Groups[1].Value,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>WebUtility.HtmlDecode(g.Last().Groups[2].Success?g.Last().Groups[2].Value:g.Last().Groups[3].Value),StringComparer.OrdinalIgnoreCase);
    internal static Uri Confirmation(string html,string fileId)
    {
        foreach(Match form in Regex.Matches(html,"<form\\b(?<attrs>[^>]*)>(?<body>.*?)</form\\s*>",RegexOptions.IgnoreCase|RegexOptions.Singleline|RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1)))
        {
            var attrs=Attributes(form.Groups["attrs"].Value);
            if(!attrs.TryGetValue("id",out var id)||id!="download-form")continue;
            if(!attrs.TryGetValue("action",out var action)||!Uri.TryCreate(action,UriKind.Absolute,out var url)||!Allowed(url)||url.Host!="drive.usercontent.google.com"||url.AbsolutePath!="/download"||url.Query.Length!=0)
                throw new IOException("Unsupported Google Drive download confirmation.");
            var values=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(Match input in Regex.Matches(form.Groups["body"].Value,"<input\\b[^>]*>",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1)))
            {
                var a=Attributes(input.Value);
                if(a.TryGetValue("name",out var name)&&name is "id" or "export" or "confirm" or "uuid"&&a.TryGetValue("value",out var value)&&value.Length<=256)values[name]=value;
            }
            if(!values.TryGetValue("id",out var selected)||selected!=fileId||!values.TryGetValue("export",out var export)||export!="download")throw new IOException("Google Drive confirmation refers to another file.");
            return new UriBuilder(url){Query=string.Join('&',values.Select(x=>Uri.EscapeDataString(x.Key)+"="+Uri.EscapeDataString(x.Value)))}.Uri;
        }
        throw new IOException("Google Drive cannot serve this file anonymously at the moment.");
    }
    internal static HttpClient Transport()=>new(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false,UseCookies=true}){Timeout=Timeout.InfiniteTimeSpan};
    internal static async Task<Uri> Resolve(HttpClient http,string fileId,CancellationToken ct)
    {
        var uri=new Uri("https://drive.usercontent.google.com/download?id="+Uri.EscapeDataString(fileId)+"&export=download&confirm=t");
        for(var i=0;i<6;i++)
        {
            if(!Allowed(uri))throw new IOException("Unsupported Google Drive redirect.");
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(20));
            using var response=await http.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            if((int)response.StatusCode is >=300 and <=399)
            {uri=response.Headers.Location is {} next?new Uri(uri,next):throw new IOException("Missing Google Drive redirect.");continue;}
            response.EnsureSuccessStatusCode();
            if(response.Content.Headers.ContentType?.MediaType is not "text/html" and not "application/xhtml+xml")return uri;
            await using var stream=await response.Content.ReadAsStreamAsync(timeout.Token);using var body=new MemoryStream();var buffer=new byte[16384];int read;
            while((read=await stream.ReadAsync(buffer,timeout.Token))>0){if(body.Length+read>524288)throw new IOException("Google Drive confirmation is too large.");body.Write(buffer,0,read);}
            uri=Confirmation(System.Text.Encoding.UTF8.GetString(body.ToArray()),fileId);
        }
        throw new IOException("Too many Google Drive confirmation steps.");
    }
}
