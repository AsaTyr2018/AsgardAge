using System.Security.Cryptography;
using System.Text.Json;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using Asgard.Companion;

namespace AAEmu.Game.Services.Companion;

public interface ICompanionTrading
{
    CompanionTradeReceipt Trade(uint accountId, CompanionTradeRequest request);
}
public sealed class CompanionTrading(IWorldManager world, IAuctionManager auctions) : ICompanionTrading
{
    private readonly object _gate = new();
    private readonly Dictionary<(uint, Guid), (string Fingerprint, CompanionTradeReceipt Receipt, DateTime Expires)> _requests = [];
    public CompanionTradeReceipt Trade(uint accountId, CompanionTradeRequest request)
    {
        if (request.RequestId == Guid.Empty || request.ExpectedItemInstanceId == 0) return new(false, "Ungültige Transaktionskennung.");
        lock (_gate)
        {
            foreach (var key in _requests.Where(x => x.Value.Expires <= DateTime.UtcNow).Select(x => x.Key).ToArray()) _requests.Remove(key);
            var keyId = (accountId, request.RequestId);
            var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
            if (_requests.TryGetValue(keyId, out var existing)) return existing.Fingerprint == fingerprint ? existing.Receipt : new(false, "Transaktionskennung wurde bereits anders verwendet.");
            if (_requests.Count >= 4096) return new(false, "Transaktionsspeicher belegt. Bitte später erneut versuchen.");
            var character = world.GetCharacterById(request.CharacterId);
            var receipt = character is null || character.AccountId != accountId
                ? new CompanionTradeReceipt(false, "Bitte mit einem eigenen Charakter im Spiel anmelden, um zu handeln.")
                : auctions.CompanionTrade(character, request);
            _requests[keyId] = (fingerprint, receipt, DateTime.UtcNow.AddHours(8));
            return receipt;
        }
    }
}
