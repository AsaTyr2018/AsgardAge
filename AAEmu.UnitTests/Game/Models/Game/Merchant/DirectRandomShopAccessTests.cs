using AAEmu.Commons.Network;
using AAEmu.Game.Core.Packets;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Merchant;

namespace AAEmu.UnitTests.Game.Models.Game.Merchant;

public class DirectRandomShopAccessTests
{
    [Test]
    public async Task ConfiguredHudCatalog_RequiresFeatureAndNormalWorldEntry()
    {
        var good = new RandomMerchantPack { Id = 7, Usable = true };
        await Assert.That(DirectRandomShopAccess.ResolveCatalog(7, true, true, true, true, _ => good)).IsEqualTo(7u);
        foreach (var flags in new[] { (false,true,true,true), (true,false,true,true), (true,true,false,true), (true,true,true,false) })
            await Assert.That(DirectRandomShopAccess.ResolveCatalog(7, flags.Item1, flags.Item2, flags.Item3, flags.Item4, _ => good)).IsEqualTo(0u);
        await Assert.That(DirectRandomShopAccess.ResolveCatalog(0, true, true, true, true, _ => good)).IsEqualTo(0u);
        await Assert.That(DirectRandomShopAccess.ResolveCatalog(uint.MaxValue, true, true, true, true, _ => good)).IsEqualTo(0u);
        await Assert.That(DirectRandomShopAccess.ResolveCatalog(7, true, true, true, true, _ => null)).IsEqualTo(0u);
        await Assert.That(DirectRandomShopAccess.ResolveCatalog(7, true, true, true, true, _ => new RandomMerchantPack { Id=7, Usable=false })).IsEqualTo(0u);
        await Assert.That(DirectRandomShopAccess.ResolveCatalog(7, true, true, true, true, _ => new RandomMerchantPack { Id=6 })).IsEqualTo(0u);
    }

    [Test]
    public async Task HudRequests_CannotChooseAnotherPackOrSpoofANearbyMerchant()
    {
        await Assert.That(DirectRandomShopAccess.ResolveRequest(7,7,0,0)).IsEqualTo(7u);
        await Assert.That(DirectRandomShopAccess.ResolveRequest(7,1,0,0)).IsEqualTo(0u);
        await Assert.That(DirectRandomShopAccess.ResolveRequest(7,7,9,0)).IsEqualTo(0u);
        await Assert.That(DirectRandomShopAccess.ResolveRequest(7,7,0,9)).IsEqualTo(0u);
        await Assert.That(DirectRandomShopAccess.ResolveRequest(0,7,0,0)).IsEqualTo(0u);
    }

    [Test]
    public async Task NativeAvailability_UsesStateSevenAndConfiguredCatalog()
    {
        var stream=new PacketStream();
        new SCRandomShopInfoResetPacket(7,23).Write(stream);
        await Assert.That(stream.GetBytes().Length).IsEqualTo(8);
        await Assert.That(stream.ReadInt32()).IsEqualTo(7);
        await Assert.That(stream.ReadUInt32()).IsEqualTo(23u);
    }
}
