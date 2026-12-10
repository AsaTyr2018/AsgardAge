using System.Net;
using AAEmu.Game.Services.Companion;
using Microsoft.AspNetCore.Http;

namespace AAEmu.UnitTests.Services;

public class UpdateFileProxyTests
{
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => Task.FromResult(respond(request));
    }

    [Test]
    [Arguments("https://example.invalid/updates/")]
    [Arguments("http://203.0.113.8/updates/")]
    [Arguments("http://127.0.0.1/other/")]
    public async Task RejectsNonPrivateOrWrongOrigin(string origin)
    { await Assert.That(() => new UpdateFileProxy(origin)).Throws<InvalidOperationException>(); }

    [Test]
    public async Task StreamsRangeAndValidatorsWithoutForwardingCredentials()
    {
        HttpRequestMessage forwarded = null;
        using var proxy = new UpdateFileProxy("http://127.0.0.1:8080/updates/", new Handler(request =>
        {
            forwarded = request;
            var result = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new StringContent("part") };
            result.Content.Headers.TryAddWithoutValidation("Content-Range", "bytes 0-3/10");
            result.Headers.TryAddWithoutValidation("ETag", "\"release-1\"");
            return result;
        }));
        var context = new DefaultHttpContext();context.Request.Method = "GET";context.Response.Body = new MemoryStream();
        context.Request.Headers.Range = "bytes=0-3";context.Request.Headers.Authorization = "Bearer must-not-forward";
        context.Request.Headers.Cookie = "must-not-forward";
        await proxy.Serve(context, "releases/launcher-1.zip");
        await Assert.That(context.Response.StatusCode).IsEqualTo(206);
        await Assert.That(context.Response.Headers.ContentRange.ToString()).IsEqualTo("bytes 0-3/10");
        await Assert.That(context.Response.Headers.ETag.ToString()).IsEqualTo("\"release-1\"");
        await Assert.That(forwarded.RequestUri.AbsolutePath).IsEqualTo("/updates/releases/launcher-1.zip");
        await Assert.That(forwarded.Headers.Range.ToString()).IsEqualTo("bytes=0-3");
        await Assert.That(forwarded.Headers.Authorization).IsNull();
        await Assert.That(forwarded.Headers.Contains("Cookie")).IsFalse();
        await Assert.That(((MemoryStream)context.Response.Body).Length).IsEqualTo(4L);
    }

    [Test]
    [Arguments("../private")]
    [Arguments("//elsewhere")]
    [Arguments("%2e%2e/private")]
    [Arguments("file?origin=elsewhere")]
    public async Task RejectsPathsThatCouldEscapeTheReleaseRoot(string path)
    {
        var calls = 0;
        using var proxy = new UpdateFileProxy("http://127.0.0.1/updates/", new Handler(_ => { calls++;return new(HttpStatusCode.OK); }));
        var context = new DefaultHttpContext();context.Request.Method = "GET";
        await proxy.Serve(context, path);
        await Assert.That(context.Response.StatusCode).IsEqualTo(400);
        await Assert.That(calls).IsEqualTo(0);
    }

    [Test]
    public async Task HeadDoesNotCopyBodyAndRedirectDoesNotLeakPrivateOrigin()
    {
        using var proxy = new UpdateFileProxy("http://127.0.0.1/updates/", new Handler(_ => new(HttpStatusCode.OK) { Content = new StringContent("file") }));
        var context = new DefaultHttpContext();context.Request.Method = "HEAD";context.Response.Body = new MemoryStream();
        await proxy.Serve(context, "file.zip");
        await Assert.That(((MemoryStream)context.Response.Body).Length).IsEqualTo(0L);
        using var redirect = new UpdateFileProxy("http://127.0.0.1/updates/", new Handler(_ =>
        { var result = new HttpResponseMessage(HttpStatusCode.Redirect);result.Headers.Location = new("http://127.0.0.1/private");return result; }));
        context = new DefaultHttpContext();context.Request.Method = "GET";
        await redirect.Serve(context, "file.zip");
        await Assert.That(context.Response.StatusCode).IsEqualTo(502);
        await Assert.That(context.Response.Headers.ContainsKey("Location")).IsFalse();
    }
}
