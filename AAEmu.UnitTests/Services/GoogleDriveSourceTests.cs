using AsgardLauncher;

namespace AAEmu.UnitTests.Services;

public class GoogleDriveSourceTests
{
    private sealed class Handler(Func<HttpRequestMessage,HttpResponseMessage> respond) : HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>Task.FromResult(respond(request));}
    [Test]
    public async Task ResolverHandlesPublicConfirmationWithoutSendingCredentials()
    {
        var calls=0;
        using var client=new HttpClient(new Handler(request=>
        {
            calls++;
            if(request.Headers.Authorization is not null||request.Headers.Contains("X-Asgard-Download-Pin"))throw new IOException("Credentials leaked.");
            if(request.RequestUri!.Query.Contains("uuid=accepted",StringComparison.Ordinal))return new(System.Net.HttpStatusCode.OK){Content=new ByteArrayContent([1,2,3])};
            return new(System.Net.HttpStatusCode.OK){Content=new StringContent("<form id='download-form' action='https://drive.usercontent.google.com/download'><input name='id' value='public-file-id'><input name='export' value='download'><input name='uuid' value='accepted'></form>",System.Text.Encoding.UTF8,"text/html")};
        }));
        var uri=await GoogleDriveSource.Resolve(client,"public-file-id",CancellationToken.None);
        await Assert.That(uri.Query.Contains("uuid=accepted",StringComparison.Ordinal)).IsTrue();await Assert.That(calls).IsEqualTo(2);
    }
    [Test]
    public async Task ConfirmationPreservesOnlyTheExpectedPublicFileAndSafeFields()
    {
        const string html="<form action='https://drive.usercontent.google.com/download' id='download-form'><input name='id' value='public-file-id'><input name='export' value='download'><input name='confirm' value='t'><input name='uuid' value='token&amp;value'><input name='other' value='ignored'></form>";
        var uri=GoogleDriveSource.Confirmation(html,"public-file-id");
        await Assert.That(uri.Query.Contains("uuid=token%26value",StringComparison.Ordinal)).IsTrue();
        await Assert.That(uri.Query.Contains("ignored",StringComparison.Ordinal)).IsFalse();
        Assert.Throws<IOException>(()=>GoogleDriveSource.Confirmation(html,"another-file-id"));
        Assert.Throws<IOException>(()=>GoogleDriveSource.Confirmation(html.Replace("https://drive.usercontent.google.com/download","https://other.invalid/download"),"public-file-id"));
    }
    [Test]
    [Arguments("http://drive.google.com/download")]
    [Arguments("https://drive.google.com.other.invalid/download")]
    [Arguments("https://user@drive.google.com/download")]
    [Arguments("https://drive.google.com:444/download")]
    [Arguments("https://accounts.google.com/signin")]
    public async Task NonDownloadAndInsecureRedirectsAreNotFollowed(string address)
    {await Assert.That(GoogleDriveSource.Allowed(new(address))).IsFalse();}
}
