using System.Security.Cryptography;
using System.Text.Json;

namespace AsgardLauncher;

internal sealed record UpdateEnvelope(string Payload,string Signature);
internal sealed record UpdateNotes(string En,string De);
internal sealed record UpdatePackage(string Path,long Size,string Sha256,string Kind="zip");
internal sealed record UpdateComponent(string Id,string Version,string MinimumVersion,UpdateNotes Notes,UpdatePackage? Package=null);
internal sealed record UpdateCatalog(int Schema,string Channel,DateTimeOffset PublishedAt,DateTimeOffset ExpiresAt,UpdateComponent[] Components);

internal static class UpdateProtocol
{
    internal const string PublicKey="MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEQkPCKtTs1unNPMABGPbcM/J2XLMEoLKkV6zxHWeeJ7xKd7iinIJsiPTvIBhQxHgSNV1tPYPVYq+DAQ54N5euAg==";
    internal static Version Version(string value)
    {
        if(!System.Version.TryParse(value,out var v)||v.Major<0||v.Minor<0)throw new InvalidDataException("Invalid update version.");
        return new(v.Major,v.Minor,Math.Max(0,v.Build),Math.Max(0,v.Revision));
    }
    internal static bool SafePath(string path)=>!string.IsNullOrEmpty(path)&&path.Length<=1024&&!path.StartsWith('/')&&
        path.Split('/').All(p=>p.Length is >0 and <=128&&p is not "." and not ".."&&p.All(c=>char.IsAsciiLetterOrDigit(c)||c is '.' or '-' or '_'));
    internal static UpdateCatalog Verify(byte[] document,DateTimeOffset now,string key=PublicKey)
    {
        var catalog=VerifyPayload<UpdateCatalog>(document,key);
        Validate(catalog,now);
        return catalog;
    }
    internal static T VerifyPayload<T>(byte[] document,string key=PublicKey)
    {
        if(document.Length>1024*1024)throw new InvalidDataException("Update manifest too large.");
        var envelope=JsonSerializer.Deserialize<UpdateEnvelope>(document)??throw new InvalidDataException("Empty update manifest.");
        var payload=Convert.FromBase64String(envelope.Payload);var signature=Convert.FromBase64String(envelope.Signature);
        using var verifier=ECDsa.Create();verifier.ImportSubjectPublicKeyInfo(Convert.FromBase64String(key),out _);
        if(!verifier.VerifyData(payload,signature,HashAlgorithmName.SHA256,DSASignatureFormat.Rfc3279DerSequence))throw new InvalidDataException("Update signature is invalid.");
        return JsonSerializer.Deserialize<T>(payload)??throw new InvalidDataException("Empty release catalog.");
    }
    private static void Validate(UpdateCatalog catalog,DateTimeOffset now)
    {
        if(catalog.Schema!=1||catalog.Channel is not "test" and not "stable"||catalog.PublishedAt>now.AddMinutes(10)||catalog.ExpiresAt<=now||catalog.ExpiresAt>catalog.PublishedAt.AddDays(366)||catalog.Components is null||catalog.Components.Length>2)
            throw new InvalidDataException("Update manifest is expired or unsupported.");
        if(catalog.Components.Select(c=>c.Id).Distinct().Count()!=catalog.Components.Length)throw new InvalidDataException("Duplicate update component.");
        foreach(var c in catalog.Components)
        {
            if(c.Id is not "launcher" and not "client"||Version(c.MinimumVersion)>Version(c.Version)||c.Notes is null||c.Notes.En.Length>8192||c.Notes.De.Length>8192)
                throw new InvalidDataException("Invalid update component.");
            if(c.Package is {} p&&(!SafePath(p.Path)||p.Size is <=0 or >137438953472||p.Sha256.Length!=64||p.Sha256.Any(x=>!char.IsAsciiHexDigit(x))||p.Kind!="zip"))
                throw new InvalidDataException("Invalid update package.");
        }
    }
}
