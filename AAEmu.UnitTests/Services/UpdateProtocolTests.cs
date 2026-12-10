using System.Security.Cryptography;
using System.Text.Json;
using AsgardLauncher;

namespace AAEmu.UnitTests.Services;

public class UpdateProtocolTests
{
    private static (byte[] Document,string PublicKey) Sign(UpdateCatalog catalog)
    {
        using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);var payload=JsonSerializer.SerializeToUtf8Bytes(catalog);
        var signature=key.SignData(payload,HashAlgorithmName.SHA256,DSASignatureFormat.Rfc3279DerSequence);
        return(JsonSerializer.SerializeToUtf8Bytes(new UpdateEnvelope(Convert.ToBase64String(payload),Convert.ToBase64String(signature))),Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()));
    }
    private static UpdateCatalog Catalog()=>new(1,"test",DateTimeOffset.UtcNow.AddMinutes(-1),DateTimeOffset.UtcNow.AddDays(30),
        [new("launcher","0.8.0","0.7.0",new("Notes","Hinweise"),new("releases/launcher-0.8.0.zip",1024,new string('a',64)))]);
    [Test]
    public async Task ValidSignatureAndVersionComparisonRecognizeAnUpdate()
    {
        var signed=Sign(Catalog());var result=UpdateProtocol.Verify(signed.Document,DateTimeOffset.UtcNow,signed.PublicKey);
        await Assert.That(result.Components.Single().Id).IsEqualTo("launcher");
        await Assert.That(UpdateProtocol.Version("0.8.0")>UpdateProtocol.Version("0.7.0.0")).IsTrue();
        await Assert.That(UpdateProtocol.Version("0.8.0")).IsEqualTo(UpdateProtocol.Version("0.8.0.0"));
    }
    [Test]
    public async Task TamperedOrExpiredCatalogCannotOfferPackages()
    {
        var signed=Sign(Catalog());var envelope=JsonSerializer.Deserialize<UpdateEnvelope>(signed.Document)!;
        var payload=Convert.FromBase64String(envelope.Payload);payload[^2]^=1;
        var tampered=JsonSerializer.SerializeToUtf8Bytes(envelope with{Payload=Convert.ToBase64String(payload)});
        Assert.Throws<InvalidDataException>(()=>UpdateProtocol.Verify(tampered,DateTimeOffset.UtcNow,signed.PublicKey));
        var expired=Sign(Catalog() with{ExpiresAt=DateTimeOffset.UtcNow.AddSeconds(-1)});
        Assert.Throws<InvalidDataException>(()=>UpdateProtocol.Verify(expired.Document,DateTimeOffset.UtcNow,expired.PublicKey));
        await Task.CompletedTask;
    }
    [Test]
    [Arguments("../private.zip")]
    [Arguments("https://elsewhere.invalid/file.zip")]
    [Arguments("//elsewhere/file.zip")]
    [Arguments("releases/%2e%2e/private.zip")]
    public async Task EvenSignedPackagePathsMustStayInsideTheUpdateRoot(string path)
    {
        var catalog=Catalog();catalog.Components[0]=catalog.Components[0] with{Package=catalog.Components[0].Package! with{Path=path}};
        var signed=Sign(catalog);Assert.Throws<InvalidDataException>(()=>UpdateProtocol.Verify(signed.Document,DateTimeOffset.UtcNow,signed.PublicKey));await Task.CompletedTask;
    }
}
