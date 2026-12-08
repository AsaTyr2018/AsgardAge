using AAEmu.Game.Core.Managers;

namespace AAEmu.Game.Services.Mcp;

public static class LoyaltyAdministration
{
    public sealed record Receipt(int Before, int After, bool Changed);

    // An absolute target plus an expected balance is retry-safe, and refuses stale
    // decisions after a purchase/timed reward instead of overwriting player spending.
    public static Receipt Set(IAccountManager accounts, uint accountId, int expected, int target)
    {
        if (expected < 0 || target is < 0 or > 1_000_000)
            throw new ArgumentOutOfRangeException(nameof(target));
        return accounts.WithAccountLock(accountId, () =>
            Apply(expected, target, () => accounts.GetAccountDetails(accountId).Loyalty,
                delta => accounts.AddLoyalty(accountId, delta)));
    }

    internal static Receipt Apply(int expected, int target, Func<int> read, Func<int, bool> credit)
    {
            var before = read();
            if (before == target) return new Receipt(before, before, false);
            if (before != expected) throw new InvalidOperationException("Loyalty balance changed. Read the wallet again before applying a new target.");
            if (!credit(target - before)) throw new InvalidOperationException("Loyalty write failed.");
            var after = read();
            if (after != target) throw new InvalidOperationException("Loyalty write could not be verified; read wallet before retrying.");
            return new Receipt(before, after, true);
    }
}
