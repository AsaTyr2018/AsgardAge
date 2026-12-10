namespace Asgard.Companion;

public sealed record CompanionChallenge(string Nonce, string Salt, int Rounds);
public sealed record CompanionLogin(string Username, string Proof, string SecondFactor = "");
public sealed record CompanionSecurityStatus(bool MfaEnabled,int RecoveryCodesRemaining);
public sealed record CompanionSecurityRequest(string CurrentPassword,string NewPassword = "",string Code = "");
public sealed record CompanionSecurityResult(bool Success,string Message,string SetupSecret = "",string SetupUri = "",string[] RecoveryCodes = null);
public sealed record CompanionRegistration(string Username, string Email, string Password, string Language = "en");
public sealed record CompanionRegistrationConfirmation(string RegistrationId, string Code);
public sealed record CompanionRegistrationResult(bool Success, string Message, string RegistrationId = "", DateTimeOffset? ExpiresAt = null);
public sealed record CompanionSession(string Token, string Username, DateTimeOffset ExpiresAt);
public sealed record CompanionLaunch(string Token, string Username, string Host, int Port, int ServerId);
public sealed record CompanionCharacter(uint Id, string Name, int Level, string Race, string Abilities,
    long Money, long BankMoney, bool Online, uint ZoneId);
public sealed record CompanionEquipment(int Slot, string SlotName, uint ItemId, string Name, uint IconId,
    int Grade, int RequiredLevel, int ItemLevel);
public sealed record CompanionCharacterStat(string Name, long Value, string Source);
public sealed record CompanionCharacterDetail(CompanionCharacter Character, string Gender, long Experience,
    int Honor, int Vocation, CompanionCharacterStat[] Stats, CompanionEquipment[] Equipment,
    DateTimeOffset CheckedAt);
public sealed record CompanionOverview(string Username, int OnlinePlayers, int LoadedZones, int AvailableZones,
    int AuctionCount, int Labor, int LocalLabor, int Loyalty, int Credits, CompanionCharacter[] Characters);
public sealed record CompanionAuction(ulong Id, uint ItemId, string Name, int Grade, int Level, string Category,
    int Quantity, long StartPrice, long BidPrice, long BuyoutPrice, string Seller, bool IsBot,
    DateTimeOffset PostedAt, DateTimeOffset EndsAt, ulong ItemInstanceId = 0);
public sealed record CompanionItem(uint Id, string Name, int Level, int RequiredLevel, string Category,
    int StackSize, string Binding, bool Sellable, bool Gradable, uint IconId = 0,
    int RecipeCount = 0, bool Internal = false);
public sealed record CompanionIngredient(uint ItemId, int Amount, int Rate = 100, int Grade = 0);
public sealed record CompanionRecipe(uint Id, string Name, string Profession, int Proficiency,
    string Workbench, int Labor, int CastMilliseconds, int RecommendedLevel,
    CompanionIngredient[] Materials, CompanionIngredient[] Products, string Note = "");
public sealed record CompanionItemDetail(CompanionItem Item, string Description,
    CompanionRecipe[] Recipes, CompanionRecipe[] UsedIn, CompanionItem[] RelatedItems);
public sealed record CompanionCatalog(CompanionItem[] Items, Dictionary<uint, string> Descriptions,
    CompanionRecipe[] Recipes, string Source, Dictionary<string,CompanionCatalogLanguage> Languages = null);
public sealed record CompanionCatalogLanguage(Dictionary<uint,string> Names,Dictionary<uint,string> Descriptions,
    Dictionary<uint,string> Recipes,Dictionary<string,string> Texts);
public sealed record CompanionPage<T>(T[] Entries, int Total, int Page, int PageSize, DateTimeOffset CheckedAt);
public sealed record CompanionQuery(string Search = "", int Page = 1, int PageSize = 100,
    string Seller = "all", string Sort = "newest", string Category = "all", bool Craftable = false, bool IncludeInternal = false,
    string Language = "en");
public sealed record CompanionTradeRequest(Guid RequestId, uint CharacterId, ulong LotId, string Mode,
    long Amount, long ExpectedBuyout, long ExpectedBid, int ExpectedQuantity, ulong ExpectedItemInstanceId);
public sealed record CompanionTradeReceipt(bool Success, string Message, long Charged = 0, bool Buyout = false);

public sealed record CompanionMap(string Key, string Name, string World, string Parent,
    double X, double Y, double Width, double Height, int ImageWidth, int ImageHeight);
public sealed record CompanionMapCatalog(CompanionMap[] Maps, uint[] TransferIds);
public sealed record CompanionPoint(double X, double Y);
public sealed record CompanionRoute(uint Id, string Name, string Kind, string World, double Speed,
    CompanionPoint[][] Segments, CompanionPoint[] Stops, bool Cyclic = false, double BoardingSeconds = 120,
    CompanionPoint[][] Connections = null);
public sealed record CompanionMarker(uint Id, string Name, string Kind, string World, uint Instance,
    double X, double Y, double Z, bool Mine);
public sealed record CompanionMapLive(DateTimeOffset CheckedAt, CompanionMarker[] Markers);
public sealed record CompanionStreet(uint Id, string World, CompanionPoint[] Points);
public sealed record CompanionAtlas(CompanionMap[] Maps, CompanionRoute[] Routes, CompanionStreet[] Streets = null);
public sealed record CompanionResourceType(uint Id, string Name, string Category, string Kind = "Standard", string Note = "");
// MapWorld is the client's cartographic group, not a simulation world. For example,
// Garden placements physically belong to main_world but use the separate Garden map.
public sealed record CompanionResourceNode(uint Id, uint TemplateId, string World, double X, double Y, double Z,
    string MapWorld = "", uint ZoneKey = 0)
{
    public string DisplayWorld => string.IsNullOrEmpty(MapWorld) ? World : MapWorld;
}
public sealed record CompanionResourceCatalog(CompanionResourceType[] Types, CompanionResourceNode[] Nodes,
    DateTimeOffset GeneratedAt, string Source);
public sealed record CompanionProjectTask(string Id, string Milestone, string Title, string Status,
    string Priority, string[] DependsOn, string Detail, string Validation);
public sealed record CompanionProject(DateTimeOffset UpdatedAt, string Version, CompanionProjectTask[] Tasks,
    Dictionary<string,Dictionary<string,string>> Translations = null);
