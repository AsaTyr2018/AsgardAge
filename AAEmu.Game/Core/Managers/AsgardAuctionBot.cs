using System.Text.Json;
using AAEmu.Commons.Utils;
using AAEmu.Game.Models.Game.Auction;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Items.Templates;
using NLog;

namespace AAEmu.Game.Core.Managers;

/// <summary>System-owned listings; never acts on the inventory or lots of a player.</summary>
public sealed class AsgardAuctionBot
{
    private const uint SellerId = 2147483000;
    private const string SellerName = "AsgardMarket";
    private const int BatchSize = 100;
    private const int MaxStoredPurchases = 200;
    private const int PurchasesPerTick = 5;
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();
    private readonly AuctionManager _auctions;
    private readonly IItemManager _items;
    private readonly INameManager _names;
    private readonly Settings _settings;
    private int _catalogCursor;
    private int _reconciling;

    internal AsgardAuctionBot(AuctionManager auctions, IItemManager items, INameManager names, Settings settings)
    {
        _auctions = auctions;
        _items = items;
        _names = names;
        _settings = settings;
        _catalogCursor = Random.Shared.Next(settings.Catalog.Count);
    }

    public static bool IsBotLot(AuctionLot lot) => lot != null && lot.ClientId == SellerId &&
        lot.ClientName == SellerName;

    // Disabled by default: operators must explicitly point to a catalog file.
    public static AsgardAuctionBot TryCreate(AuctionManager auctions, IItemManager items, INameManager names)
    {
        var path = Environment.GetEnvironmentVariable("ASGARD_AUCTION_BOT_CONFIG");
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (settings == null || settings.TargetCount is < 1 or > 10000 || settings.Catalog == null || settings.Catalog.Count == 0)
                throw new InvalidDataException("Invalid auction bot target or empty catalog");
            if (names.GetCharacterName(SellerId) != null || names.GetCharacterId(SellerName.NormalizeName()) != 0)
                throw new InvalidDataException("The reserved bot identity conflicts with a player");
            foreach (var entry in settings.Catalog)
            {
                var template = items.GetTemplate(entry.TemplateId);
                if (template == null || !template.Sellable || template.BindType is not (ItemBindType.Normal or ItemBindType.BindOnEquip) ||
                    template.AuctionCategoryA <= 0 || template.ExpAbsLifetime > 0 || template.ExpOnlineLifetime > 0 ||
                    template.ExpDate > DateTime.MinValue || template.LootQuestId != 0 || entry.Quantity < 1 ||
                    entry.Quantity > template.MaxCount || entry.Buyout < 1 || entry.Grade > 11 ||
                    (entry.Grade > 0 && !template.Gradable))
                    throw new InvalidDataException($"Invalid or non-tradeable catalog entry {entry.TemplateId}");
            }
            Log.Info("Asgard auction bot enabled: target {Target}, {Count} catalog entries", settings.TargetCount, settings.Catalog.Count);
            return new AsgardAuctionBot(auctions, items, names, settings);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Asgard auction bot disabled: invalid configuration");
            return null;
        }
    }

    public void Reconcile()
    {
        if (Interlocked.Exchange(ref _reconciling, 1) != 0)
            return;
        try
        {
            ReconcileOnce();
        }
        finally
        {
            Volatile.Write(ref _reconciling, 0);
        }
    }

    private void ReconcileOnce()
    {
        if (_names.GetCharacterName(SellerId) != null || _names.GetCharacterId(SellerName.NormalizeName()) != 0)
        {
            Log.Error("Asgard auction bot stopped: reserved identity conflicts with a player");
            return;
        }
        var existing = _auctions.AuctionLots.Values.Count(IsBotLot);
        var missing = Math.Min(BatchSize, _settings.TargetCount - existing);
        var container = _items.GetItemContainerForCharacter(SellerId, SlotType.Auction, null, 0);
        var stock = _items.GetItemContainerForCharacter(SellerId, SlotType.Bank, null, 0);
        for (var i = 0; i < missing; i++)
        {
            var storedItem = stock.Items.FirstOrDefault(item => _settings.Catalog.Any(e => e.TemplateId == item.TemplateId && e.Grade == item.Grade));
            Entry entry;
            Item item;
            if (storedItem != null)
            {
                entry = _settings.Catalog.First(e => e.TemplateId == storedItem.TemplateId && e.Grade == storedItem.Grade);
                item = storedItem;
                if (!container.AddOrMoveExistingItem(ItemTaskType.Invalid, item))
                {
                    Log.Error("Asgard auction bot could not relist purchased item {Item}", item.Id);
                    break;
                }
            }
            else
            {
                entry = _settings.Catalog[_catalogCursor++ % _settings.Catalog.Count];
                if (_catalogCursor == int.MaxValue) _catalogCursor = 0;
                // Every lot owns its own escrow item. AcquireDefaultItemEx merges matching
                // stacks, which would mutate an already listed lot when stock is replenished.
                item = _items.Create(entry.TemplateId, entry.Quantity, entry.Grade, true);
                if (item == null || !container.AddOrMoveExistingItem(ItemTaskType.Invalid, item))
                {
                    if (item != null) _items.ReleaseId(item.Id);
                    Log.Error("Asgard auction bot failed creating template {Template}; stopping batch", entry.TemplateId);
                    break;
                }
            }
            var buyout = (int)Math.Clamp((long)entry.Buyout * item.Count / entry.Quantity, 1, int.MaxValue);
            var lot = _auctions.CreateAuctionLot(SellerId, SellerName, item,
                (int)Math.Max(1L, (long)buyout * 4 / 5), buyout, AuctionDuration.AuctionDuration48Hours,
                item.Count, item.Count);
            // Stagger expiry so a fresh catalog does not expire in one large wave.
            lot.EndTime = lot.PostDate.AddHours(24 + Random.Shared.NextDouble() * 24);
            _auctions.AddAuctionLot(lot);
        }
        if (missing > 0)
            Log.Info("Asgard auction bot stock: {Count}/{Target}", _auctions.AuctionLots.Values.Count(IsBotLot), _settings.TargetCount);

        // Buy only catalogued, matching-grade items at no more than half the bot's
        // configured selling price. Keep acquired items for later re-listing.
        var bought = 0;
        foreach (var lot in _auctions.AuctionLots.Values.Where(l => !IsBotLot(l) && l.Item != null).ToArray())
        {
            if (bought >= PurchasesPerTick || stock.Items.Count >= MaxStoredPurchases) break;
            var entry = _settings.Catalog.FirstOrDefault(e => e.TemplateId == lot.Item.TemplateId && e.Grade == lot.Item.Grade);
            if (entry == null || lot.Item.Count <= 0) continue;
            var limit = PurchaseLimit(entry, lot.Item.Count);
            if (_auctions.BuyPlayerLotForBot(lot, stock, limit)) bought++;
        }
        if (bought > 0) Log.Info("Asgard auction bot bought {Count} player listings", bought);
    }

    internal static int PurchaseLimit(Entry entry, int count) =>
        entry == null || entry.Quantity <= 0 || count <= 0 ? 0 :
        (int)Math.Clamp((long)entry.Buyout * count / entry.Quantity / 2, 0, int.MaxValue);

    public sealed class Settings
    {
        public int TargetCount { get; set; }
        public List<Entry> Catalog { get; set; } = [];
    }

    public sealed class Entry
    {
        public uint TemplateId { get; set; }
        public int Quantity { get; set; }
        public byte Grade { get; set; }
        public int Buyout { get; set; }
    }
}
