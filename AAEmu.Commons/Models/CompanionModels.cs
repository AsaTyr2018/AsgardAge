namespace Asgard.Companion;

public sealed record CompanionChallenge(string Nonce, string Salt, int Rounds);
public sealed record CompanionLogin(string Username, string Proof);
public sealed record CompanionSession(string Token, string Username, DateTimeOffset ExpiresAt);
public sealed record CompanionLaunch(string Token, string Username, string Host, int Port, int ServerId);
public sealed record CompanionCharacter(uint Id, string Name, int Level, string Race, string Abilities,
    long Money, long BankMoney, bool Online, uint ZoneId);
public sealed record CompanionOverview(string Username, int OnlinePlayers, int LoadedZones, int AvailableZones,
    int AuctionCount, int Labor, int LocalLabor, int Loyalty, int Credits, CompanionCharacter[] Characters);
public sealed record CompanionAuction(ulong Id, uint ItemId, string Name, int Grade, int Level, string Category,
    int Quantity, long StartPrice, long BidPrice, long BuyoutPrice, string Seller, bool IsBot,
    DateTimeOffset PostedAt, DateTimeOffset EndsAt, ulong ItemInstanceId = 0);
public sealed record CompanionItem(uint Id, string Name, int Level, int RequiredLevel, string Category,
    int StackSize, string Binding, bool Sellable, bool Gradable);
public sealed record CompanionPage<T>(T[] Entries, int Total, int Page, int PageSize, DateTimeOffset CheckedAt);
public sealed record CompanionQuery(string Search = "", int Page = 1, int PageSize = 100,
    string Seller = "all", string Sort = "newest", string Category = "all");
public sealed record CompanionTradeRequest(Guid RequestId, uint CharacterId, ulong LotId, string Mode,
    long Amount, long ExpectedBuyout, long ExpectedBid, int ExpectedQuantity, ulong ExpectedItemInstanceId);
public sealed record CompanionTradeReceipt(bool Success, string Message, long Charged = 0, bool Buyout = false);
