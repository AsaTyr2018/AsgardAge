using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AAEmu.Game.Models;
using Microsoft.AspNetCore.Http;

namespace AAEmu.Game.Services.Companion;

/// <summary>PIN-gated launcher downloads. PINs never appear in URLs, public manifests or HTML.</summary>
public sealed class LauncherDownloadGate
{
    private const string Cookie="__Secure-AsgardDownload";
    private readonly byte[] _salt,_hash,_ticketKey;
    private readonly string _origin,_package;
    private readonly ConcurrentDictionary<string,Attempt> _attempts=new();
    private sealed class Attempt { internal DateTimeOffset Start=DateTimeOffset.UtcNow;internal int Count; }
    public LauncherDownloadGate(AppConfiguration.UpdateHostingConfig config)
    {
        var fields=config.DownloadPinHash.Split('$');
        if(fields.Length!=4||fields[0]!="pbkdf2-sha256"||fields[1]!="300000")throw new InvalidOperationException("Invalid download PIN hash configuration.");
        _salt=Convert.FromBase64String(fields[2]);_hash=Convert.FromBase64String(fields[3]);_ticketKey=Convert.FromBase64String(config.DownloadTicketKey);
        if(_salt.Length!=16||_hash.Length!=32||_ticketKey.Length!=32)throw new InvalidOperationException("Invalid download gate key sizes.");
        if(!Uri.TryCreate(config.DownloadPublicOrigin,UriKind.Absolute,out var origin)||origin.Scheme!="https"||origin.UserInfo.Length!=0||origin.PathAndQuery!="/"||origin.Fragment.Length!=0)throw new InvalidOperationException("Download portal needs an HTTPS origin.");
        _origin=origin.GetLeftPart(UriPartial.Authority);
        _package=config.LauncherPackagePath;
        if(!Protected(_package)||!SafePath(_package))throw new InvalidOperationException("Invalid launcher download path.");
    }
    private static bool SafePath(string path)=>path.Split('/').All(p=>p.Length is >0 and <=128&&p is not "." and not ".."&&p.All(c=>char.IsAsciiLetterOrDigit(c)||c is '.' or '-' or '_'));
    public static bool Protected(string path)=>path.StartsWith("releases/launcher-",StringComparison.OrdinalIgnoreCase)&&path.EndsWith(".zip",StringComparison.OrdinalIgnoreCase);
    private bool Ticket(HttpContext c)
    {
        if(!c.Request.Cookies.TryGetValue(Cookie,out var value)||value.Length>256)return false;
        var parts=value.Split('.');
        if(parts.Length!=3||!long.TryParse(parts[0],NumberStyles.None,CultureInfo.InvariantCulture,out var expires)||expires<DateTimeOffset.UtcNow.ToUnixTimeSeconds()||expires>DateTimeOffset.UtcNow.AddMinutes(31).ToUnixTimeSeconds())return false;
        try{return CryptographicOperations.FixedTimeEquals(Convert.FromHexString(parts[2]),HMACSHA256.HashData(_ticketKey,Encoding.ASCII.GetBytes(parts[0]+"."+parts[1])));}
        catch(FormatException){return false;}
    }
    private void Issue(HttpContext c)
    {
        var body=DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)+"."+Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var ticket=body+"."+Convert.ToHexString(HMACSHA256.HashData(_ticketKey,Encoding.ASCII.GetBytes(body)));
        c.Response.Cookies.Append(Cookie,ticket,new CookieOptions{HttpOnly=true,Secure=true,SameSite=SameSiteMode.Strict,Path="/",MaxAge=TimeSpan.FromMinutes(30),IsEssential=true});
    }
    private async Task<bool> VerifyPin(HttpContext c,string value)
    {
        var key=c.Connection.RemoteIpAddress?.ToString()??"unknown";
        if(_attempts.Count>4096)foreach(var old in _attempts.Where(x=>x.Value.Start<DateTimeOffset.UtcNow.AddMinutes(-10)))_attempts.TryRemove(old.Key,out _);
        if(_attempts.Count>4096&&!_attempts.ContainsKey(key)){c.Response.StatusCode=429;return false;}
        var attempts=_attempts.GetOrAdd(key,_=>new());
        lock(attempts)
        {
            if(attempts.Start<DateTimeOffset.UtcNow.AddMinutes(-10)){attempts.Start=DateTimeOffset.UtcNow;attempts.Count=0;}
            if(attempts.Count>=5){c.Response.StatusCode=429;c.Response.Headers.RetryAfter="600";return false;}
            attempts.Count++;
        }
        if(value.Length is <4 or >32)return false;
        var actual=await Task.Run(()=>Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(value),_salt,300000,HashAlgorithmName.SHA256,32));
        if(!CryptographicOperations.FixedTimeEquals(actual,_hash))return false;
        lock(attempts){attempts.Count=0;}
        Issue(c);return true;
    }
    public async Task<bool> Authorize(HttpContext c,string path)
    {
        if(!Protected(path))return true;
        c.Response.Headers.CacheControl="private, no-store";c.Response.Headers.Vary="Cookie, X-Asgard-Download-Pin";
        if(Ticket(c))return true;
        var pin=c.Request.Headers["X-Asgard-Download-Pin"].ToString();
        if(pin.Length>0&&await VerifyPin(c,pin))return true;
        if(c.Response.StatusCode!=429)c.Response.StatusCode=401;
        return false;
    }
    public async Task Portal(HttpContext c)
    {
        c.Response.Headers.CacheControl="private, no-store";c.Response.Headers.XContentTypeOptions="nosniff";
        c.Response.Headers["Content-Security-Policy"]="default-src 'none'; img-src 'self'; media-src 'self'; style-src 'unsafe-inline'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'";
        // Basic form posts can send Origin:null under no-referrer (including Firefox).
        // Keep the real same-origin POST origin while withholding cross-origin referrers.
        c.Response.Headers["Referrer-Policy"]="same-origin";c.Response.ContentType="text/html; charset=utf-8";
        var suppliedOrigin=c.Request.Headers.Origin.ToString();
        if(suppliedOrigin.Length>0&&!string.Equals(suppliedOrigin,_origin,StringComparison.OrdinalIgnoreCase)){c.Response.StatusCode=403;return;}
        var german=c.Request.Query["lang"]=="de";var allowed=Ticket(c);var error="";
        if(HttpMethods.IsPost(c.Request.Method)&&!allowed)
        {
            if(!c.Request.HasFormContentType){c.Response.StatusCode=415;return;}
            var form=await c.Request.ReadFormAsync(c.RequestAborted);
            allowed=await VerifyPin(c,form["pin"].ToString());
            if(allowed){c.Response.StatusCode=303;c.Response.Headers.Location="/downloads/launcher/"+(german?"?lang=de":"");return;}
            if(c.Response.StatusCode==429)error=german?"Zu viele Versuche. Bitte warte zehn Minuten.":"Too many attempts. Please wait ten minutes.";
            else{c.Response.StatusCode=401;error=german?"Die PIN ist nicht korrekt. Bitte versuche es erneut.":"Incorrect PIN. Please try again.";}
        }
        await c.Response.WriteAsync(LauncherDownloadPage.Render(allowed,_package,german,error),c.RequestAborted);
    }
}
