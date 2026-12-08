using AAEmu.Game.Core.Packets.C2G;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.DoodadObj.Funcs;
using AAEmu.Game.Models.Game.DoodadObj.Templates;

namespace AAEmu.UnitTests.Game.Core.Packets.C2G;

public sealed class CSDoodadPurchaseItemPacketTests
{
    // Recorded Mirage refusal: template 4847, active phase 11991, client type 10391.
    // Both shipped databases bind doodad_funcs.id 10391 to purchase definition 228.
    private static DoodadFunc Farmhouse() => new()
    { FuncKey = 10391, FuncId = 228, GroupId = 11991, FuncType = nameof(DoodadFuncPurchase), SkillId = 14569, NextPhase = 11992 };

    [Test]
    public async Task RecordedMirageInteraction_ResolvesItsActualPurchaseAndPrice()
    {
        var row = Farmhouse();uint lookedUp = 0;
        var purchase = new DoodadFuncPurchase { Id = 228, ItemId = 21165, Count = 1, CoinItemId = 23633, CoinCount = 300 };
        var result = CSDoodadPurchaseItemPacket.ResolveCurrentPurchase([row], 10391, (id, type) =>
        { lookedUp = id;return id == 228 && type == nameof(DoodadFuncPurchase) ? purchase : null; });
        await Assert.That(result.HasValue).IsTrue();
        await Assert.That(lookedUp).IsEqualTo(228u);
        await Assert.That(ReferenceEquals(result!.Value.Func, row)).IsTrue();
        await Assert.That(ReferenceEquals(result.Value.Purchase, purchase)).IsTrue();
        await Assert.That(result.Value.Purchase.CoinCount).IsEqualTo(300);
    }
    [Test]
    [Arguments(228u)] // actual_func_id must not be accepted as a wire interaction id.
    [Arguments(999999u)]
    public async Task UnofferedInteraction_NeverLooksUpAPurchase(uint wireKey)
    {
        var result = CSDoodadPurchaseItemPacket.ResolveCurrentPurchase([Farmhouse()], wireKey,
            (_, _) => throw new InvalidOperationException("Unrelated definition lookup"));
        await Assert.That(result.HasValue).IsFalse();
    }
    [Test]
    public async Task WrongPhaseAndNonPurchaseRows_CannotReuseTheCapturedKey()
    {
        var empty = CSDoodadPurchaseItemPacket.ResolveCurrentPurchase([], 10391,
            (_, _) => throw new InvalidOperationException("Inactive phase"));
        var other = Farmhouse();other.FuncType = nameof(DoodadFuncLootItem);
        var wrongType = CSDoodadPurchaseItemPacket.ResolveCurrentPurchase([other], 10391,
            (_, _) => throw new InvalidOperationException("Non-purchase interaction"));
        await Assert.That(empty.HasValue).IsFalse();
        await Assert.That(wrongType.HasValue).IsFalse();
    }
    [Test]
    public async Task MissingOrWrongTemplate_IsRejectedEvenWithAnActiveInteraction()
    {
        var missing = CSDoodadPurchaseItemPacket.ResolveCurrentPurchase([Farmhouse()], 10391, (_, _) => null);
        var wrong = CSDoodadPurchaseItemPacket.ResolveCurrentPurchase([Farmhouse()], 10391, (_, _) => new DoodadFuncLootItem());
        await Assert.That(missing.HasValue).IsFalse();
        await Assert.That(wrong.HasValue).IsFalse();
    }
}
