using System.Net;
using System.Security.Cryptography;
using System.Text;
using AAEmu.Game.Models;
using AAEmu.Game.Services.Companion;
using Microsoft.AspNetCore.Http;

namespace AAEmu.UnitTests.Services;

public class LauncherDownloadGateTests
{
    private static LauncherDownloadGate Create(string pin)
    {
        var salt=RandomNumberGenerator.GetBytes(16);var hash=Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pin),salt,300000,HashAlgorithmName.SHA256,32);
        return new(new AppConfiguration.UpdateHostingConfig{DownloadPinHash="pbkdf2-sha256$300000$"+Convert.ToBase64String(salt)+"$"+Convert.ToBase64String(hash),DownloadTicketKey=Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),DownloadPublicOrigin="https://game.example.test/",LauncherPackagePath="releases/launcher-0.9.0-win-x64.zip"});
    }
    private static DefaultHttpContext Context(){var c=new DefaultHttpContext();c.Connection.RemoteIpAddress=IPAddress.Loopback;c.Response.Body=new MemoryStream();return c;}
    [Test]
    public async Task DirectLauncherDownloadsRequirePinAndTicketsCannotBeForged()
    {
        var gate=Create("test-access-code");var denied=Context();
        await Assert.That(await gate.Authorize(denied,"releases/launcher-0.8.1-win-x64.zip")).IsFalse();
        await Assert.That(denied.Response.StatusCode).IsEqualTo(401);
        var allowed=Context();allowed.Request.Headers["X-Asgard-Download-Pin"]="test-access-code";
        await Assert.That(await gate.Authorize(allowed,"releases/launcher-0.9.0-win-x64.zip")).IsTrue();
        var cookie=allowed.Response.Headers.SetCookie.ToString().Split(';')[0];var subsequent=Context();subsequent.Request.Headers.Cookie=cookie;
        await Assert.That(await gate.Authorize(subsequent,"releases/launcher-0.9.0-win-x64.zip")).IsTrue();
        var forged=Context();forged.Request.Headers.Cookie=cookie[..^1]+(cookie[^1]=='0'?'1':'0');
        await Assert.That(await gate.Authorize(forged,"releases/launcher-0.9.0-win-x64.zip")).IsFalse();
        await Assert.That(await gate.Authorize(Context(),"channels/test/manifest.json")).IsTrue();
    }
    [Test]
    public async Task FailedPinsAreRateLimitedAndCrossOriginFormsAreRejected()
    {
        var gate=Create("test-access-code");
        for(var i=0;i<6;i++){var c=Context();c.Request.Headers["X-Asgard-Download-Pin"]="wrong";await gate.Authorize(c,"releases/launcher-a.zip");if(i==5)await Assert.That(c.Response.StatusCode).IsEqualTo(429);}
        var cross=Context();cross.Request.Method="POST";cross.Request.Headers.Origin="https://other.example.test";
        await gate.Portal(cross);await Assert.That(cross.Response.StatusCode).IsEqualTo(403);
    }
    [Test]
    public async Task BrowserFormUsesSameOriginPolicyAndUnlocksOnlyWithCorrectPin()
    {
        var gate=Create("test-access-code");var page=Context();page.Request.Method="GET";
        await gate.Portal(page);
        await Assert.That(page.Response.Headers["Referrer-Policy"].ToString()).IsEqualTo("same-origin");
        var form=Context();form.Request.Method="POST";form.Request.Headers.Origin="https://game.example.test";
        form.Request.ContentType="application/x-www-form-urlencoded";
        var bytes=Encoding.UTF8.GetBytes("pin=test-access-code");form.Request.ContentLength=bytes.Length;form.Request.Body=new MemoryStream(bytes);
        await gate.Portal(form);
        await Assert.That(form.Response.StatusCode).IsEqualTo(303);
        await Assert.That(form.Response.Headers.Location.ToString()).IsEqualTo("/downloads/launcher/");
        var cookie=form.Response.Headers.SetCookie.ToString();
        await Assert.That(cookie.Contains("httponly",StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(cookie.Contains("secure",StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(cookie.Contains("samesite=strict",StringComparison.OrdinalIgnoreCase)).IsTrue();
        var download=Context();download.Request.Headers.Cookie=cookie.Split(';')[0];
        await Assert.That(await gate.Authorize(download,"releases/launcher-0.9.0-win-x64.zip")).IsTrue();
    }
    [Test]
    public async Task NullAndForeignOriginsRemainRejectedEvenWithSameOriginFetchMetadata()
    {
        var gate=Create("test-access-code");
        foreach(var origin in new[]{"null","https://other.example.test"})
        {
            var form=Context();form.Request.Method="POST";form.Request.Headers.Origin=origin;
            form.Request.Headers["Sec-Fetch-Site"]="same-origin";
            await gate.Portal(form);await Assert.That(form.Response.StatusCode).IsEqualTo(403);
            await Assert.That(form.Response.Headers.SetCookie.ToString()).IsEqualTo("");
        }
    }
    [Test]
    public async Task DownloadPageSupportsBothLanguagesAndNeverRendersEnteredPins()
    {
        var gate=Create("test-access-code");
        var english=Context();english.Request.Method="GET";await gate.Portal(english);english.Response.Body.Position=0;
        var en=await new StreamReader(english.Response.Body).ReadToEndAsync();
        await Assert.That(en.Contains("/updates/assets/asgard-coast.png",StringComparison.Ordinal)).IsTrue();
        await Assert.That(en.Contains("name=pin type=password",StringComparison.Ordinal)).IsTrue();
        await Assert.That(en.Contains("test-access-code",StringComparison.Ordinal)).IsFalse();
        var german=Context();german.Request.Method="GET";german.Request.QueryString=new("?lang=de");await gate.Portal(german);german.Response.Body.Position=0;
        var de=await new StreamReader(german.Response.Body).ReadToEndAsync();
        await Assert.That(de.Contains("<html lang=\"de\">",StringComparison.Ordinal)).IsTrue();
        await Assert.That(de.Contains("Abenteuer freischalten",StringComparison.Ordinal)).IsTrue();
        await Assert.That(german.Response.Headers["Content-Security-Policy"].ToString().Contains("img-src 'self'",StringComparison.Ordinal)).IsTrue();
    }
}
