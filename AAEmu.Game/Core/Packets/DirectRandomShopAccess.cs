using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Features;
using AAEmu.Game.Models.Game.Merchant;

namespace AAEmu.Game.Core.Packets;

/// <summary>Server-owned catalog and world restrictions for the native HUD random shop.</summary>
internal static class DirectRandomShopAccess
{
    internal const sbyte ShopType = 6;

    internal static uint ResolveCatalog(uint configuredPack, bool enabled, bool online,
        bool mainWorld, bool defaultInstance, Func<uint, RandomMerchantPack> lookup)
    {
        if (configuredPack == 0 || configuredPack > int.MaxValue || !enabled || !online || !mainWorld || !defaultInstance)
            return 0;
        return lookup?.Invoke(configuredPack) is { Usable: true } pack && pack.Id == configuredPack ? configuredPack : 0;
    }

    internal static uint CurrentCatalog(Character character) => ResolveCatalog(
        AppConfiguration.Instance.World.DirectRandomShopPackId,
        FeaturesManager.Fsets?.Check(Feature.use_palos_shop) == true,
        character?.IsOnline == true,
        character?.ParentWorld?.Template?.Id == WorldManager.DefaultWorldTemplateId,
        character?.Transform?.InstanceId == WorldManager.DefaultInstanceId,
        id => RandomMerchantManager.Instance.TryGetPack(id));

    internal static uint ResolveRequest(uint catalog, uint requestedPack, uint npcId, uint doodadId) =>
        catalog != 0 && requestedPack == catalog && npcId == 0 && doodadId == 0 ? catalog : 0;

    internal static void SendAvailability(Character character)
    {
        if (character?.Connection == null)
            return;
        // Native SCRandomShopInfoReset(state 7) assigns the direct pack and raises RANDOM_SHOP_INFO.
        // Zero clears availability; no offers are rolled and no currency is charged here.
        character.SendPacket(new SCRandomShopInfoResetPacket(7, checked((int)CurrentCatalog(character))));
    }
}
