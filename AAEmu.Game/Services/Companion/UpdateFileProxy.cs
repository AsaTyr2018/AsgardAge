using System.Net;
using Microsoft.AspNetCore.Http;

namespace AAEmu.Game.Services.Companion;

/// <summary>Read-only streaming gateway to a fixed private update-file origin.</summary>
public sealed class UpdateFileProxy : IDisposable
{
    private readonly Uri _origin;
    private readonly HttpClient _client;
    private readonly LauncherDownloadGate _downloads;
    private static readonly string[] RequestHeaders = ["Range", "If-Range", "If-None-Match", "If-Modified-Since"];
    private static readonly string[] ResponseHeaders = ["Content-Type", "Content-Length", "Content-Range", "Content-Disposition", "ETag", "Last-Modified", "Accept-Ranges", "Cache-Control", "Expires", "Content-Encoding"];

    public UpdateFileProxy(string origin, HttpMessageHandler handler = null, LauncherDownloadGate downloads = null)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out _origin) || _origin.Scheme != "http" ||
            _origin.UserInfo.Length != 0 || _origin.Query.Length != 0 || _origin.Fragment.Length != 0 ||
            _origin.AbsolutePath != "/updates/" || !IPAddress.TryParse(_origin.Host, out var address) || !Private(address))
            throw new InvalidOperationException("Update origin requires a fixed private HTTP address ending in /updates/.");
        _downloads=downloads;
        _client = new HttpClient(handler ?? new SocketsHttpHandler
        {
            UseProxy = false, AllowAutoRedirect = false, UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(5)
        }) { Timeout = Timeout.InfiniteTimeSpan };
    }

    private static bool Private(IPAddress address)
    {
        if (IPAddress.IsLoopback(address)) return true;
        var bytes = address.GetAddressBytes();
        return bytes.Length == 4 && (bytes[0] == 10 || bytes[0] == 172 && bytes[1] is >= 16 and <= 31 || bytes[0] == 192 && bytes[1] == 168);
    }

    public async Task Serve(HttpContext context, string path)
    {
        if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
        { context.Response.StatusCode = 405; return; }
        path ??= "";
        var parts = path.Split('/');
        if (path.Length > 1024 || path.StartsWith('/') || path.Contains("//", StringComparison.Ordinal) || parts.Any(p => p.Length > 128 || p is "." or ".." ||
                p.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '.' and not '-' and not '_')))
        { context.Response.StatusCode = 400; return; }
        if(_downloads is not null&&!await _downloads.Authorize(context,path))return;
        using var request = new HttpRequestMessage(new HttpMethod(context.Request.Method), new Uri(_origin, string.Join('/', parts.Select(Uri.EscapeDataString))));
        foreach (var header in RequestHeaders)
            if (context.Request.Headers.TryGetValue(header, out var value)) request.Headers.TryAddWithoutValidation(header, value.ToArray());
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            timeout.CancelAfter(Timeout.InfiniteTimeSpan);
            // Never follow an origin redirect or publish its private Location address.
            if ((int)response.StatusCode is >= 300 and <= 399 && response.StatusCode != HttpStatusCode.NotModified)
            { context.Response.StatusCode = 502; return; }
            context.Response.StatusCode = (int)response.StatusCode;
            foreach (var header in ResponseHeaders)
            {
                if (response.Headers.TryGetValues(header, out var values) || response.Content.Headers.TryGetValues(header, out values))
                    context.Response.Headers[header] = values.ToArray();
            }
            context.Response.Headers.XContentTypeOptions = "nosniff";
            if(_downloads is not null&&LauncherDownloadGate.Protected(path))context.Response.Headers.CacheControl="private, no-store";
            if (!HttpMethods.IsHead(context.Request.Method))
                await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            if (context.Response.HasStarted) { context.Abort(); return; }
            context.Response.Headers.Clear();
            context.Response.StatusCode = context.RequestAborted.IsCancellationRequested ? 499 : 502;
        }
    }

    public void Dispose() => _client.Dispose();
}
