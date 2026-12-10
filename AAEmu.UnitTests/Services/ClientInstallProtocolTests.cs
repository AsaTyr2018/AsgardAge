using System.Security.Cryptography;
using System.Text.Json;
using AsgardLauncher;

namespace AAEmu.UnitTests.Services;

public class ClientInstallProtocolTests
{
    [Test]
    [Arguments("../file")]
    [Arguments("Bin64/con.exe")]
    [Arguments("Bin64/file.")]
    [Arguments("Bin64/file:stream")]
    [Arguments("C:/file")]
    [Arguments("/file")]
    public async Task UnsafeWindowsPathsAreRejected(string path)
    {Assert.Throws<InvalidDataException>(()=>ClientInstallProtocol.Inside(Path.GetTempPath(),path));await Task.CompletedTask;}
    [Test]
    public async Task SignedCatalogAcceptsOnlyBoundedKnownPackageFormats()
    {
        using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);var now=DateTimeOffset.UtcNow;
        var catalog=new ClientInstallCatalog(1,"0.9.0",now,now.AddDays(30),new("releases/base.7z",100,new string('a',64),"7z"),200,
            new("releases/overlay.zip",100,new string('b',64)),new("releases/extractor.zip",100,new string('c',64)),new string('d',64));
        byte[] Sign(ClientInstallCatalog c)
        {var data=JsonSerializer.SerializeToUtf8Bytes(c);return JsonSerializer.SerializeToUtf8Bytes(new UpdateEnvelope(Convert.ToBase64String(data),Convert.ToBase64String(key.SignData(data,HashAlgorithmName.SHA256,DSASignatureFormat.Rfc3279DerSequence))));}
        var spki=Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        await Assert.That(ClientInstallProtocol.Verify(Sign(catalog),now,spki).Version).IsEqualTo("0.9.0");
        Assert.Throws<InvalidDataException>(()=>ClientInstallProtocol.Verify(Sign(catalog with{Archive=catalog.Archive with{Path="../escape.7z"}}),now,spki));
        Assert.Throws<InvalidDataException>(()=>ClientInstallProtocol.Verify(Sign(catalog with{ExpiresAt=now.AddSeconds(-1)}),now,spki));
        Assert.Throws<InvalidDataException>(()=>ClientInstallProtocol.Verify(Sign(catalog with{Archive=catalog.Archive with{Kind="exe"}}),now,spki));
        Assert.Throws<InvalidDataException>(()=>ClientInstallProtocol.Verify(Sign(catalog with{GoogleDriveFileId="https://other.invalid/file"}),now,spki));
    }
}
