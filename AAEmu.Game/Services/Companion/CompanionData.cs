using System.Security.Cryptography;
using System.Text;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.StaticValues;
using AAEmu.Commons.Utils.DB;
using Asgard.Companion;

namespace AAEmu.Game.Services.Companion;

public interface ICompanionData
{
    CompanionOverview Overview(uint accountId, string username);
    CompanionPage<CompanionAuction> Auctions(CompanionQuery query);
    CompanionPage<CompanionItem> Items(CompanionQuery query);
    CompanionCharacterDetail Character(uint accountId, uint characterId, string language) => null;
}

public sealed class CompanionData(IWorldManager world, IAuctionManager auctions, IItemManager items,
    ILocalizationManager localization, IAccountManager accounts, CompanionItemCatalog catalog = null) : ICompanionData
{
    public CompanionCharacterDetail Character(uint accountId, uint characterId, string language)
    {
        // Ownership is checked against persistence before looking at live state or equipment.
        // Never load a Character merely to inspect it: Load has gameplay side effects.
        using var connection = MySQL.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name,level,race,gender,ability1,ability2,ability3,money,money2,zone_id,experience,hp,mp,honor_point,vocation_point FROM characters WHERE id=@id AND account_id=@account AND deleted=0 LIMIT 1";
        command.Parameters.AddWithValue("@id",characterId);command.Parameters.AddWithValue("@account",accountId);
        using var reader = command.ExecuteReader();
        if(!reader.Read())return null;
        var live=world.GetCharacterById(characterId);
        if(live?.AccountId!=accountId)live=null;
        var summary=new CompanionCharacter(characterId,live?.Name??reader.GetString(0),live?.Level??reader.GetInt32(1),
            live?.Race.ToString()??((Race)reader.GetInt32(2)).ToString(),
            live is null ? $"{Ability(reader.GetInt32(4))} / {Ability(reader.GetInt32(5))} / {Ability(reader.GetInt32(6))}" :
                $"{Ability((int)live.Ability1)} / {Ability((int)live.Ability2)} / {Ability((int)live.Ability3)}",
            live?.Money??reader.GetInt64(7),live?.Money2??reader.GetInt64(8),live is not null,live?.Transform.ZoneId??reader.GetUInt32(9));
        var stats=new List<CompanionCharacterStat>{new("Health",live?.Hp??reader.GetInt32(11),live is null?"saved":"live"),
            new("Mana",live?.Mp??reader.GetInt32(12),live is null?"saved":"live")};
        if(live is not null)
        {
            stats.AddRange([new("Maximum health",live.MaxHp,"live"),new("Maximum mana",live.MaxMp,"live"),
                new("Strength",live.Str,"live"),new("Agility",live.Dex,"live"),new("Stamina",live.Sta,"live"),
                new("Intelligence",live.Int,"live"),new("Spirit",live.Spi,"live"),new("Physical defense",live.Armor,"live"),
                new("Magic defense",live.MagicResistance,"live"),new("Equipment score",live.GearScore,"live")]);
        }
        var gender=live?.Gender.ToString()??((Gender)reader.GetInt32(3)).ToString();
        var experience=live?.Experience??reader.GetInt32(10);
        var honor=live?.HonorPoint??reader.GetInt32(13);var vocation=live?.VocationPoint??reader.GetInt32(14);
        reader.Close();
        var gear=new List<CompanionEquipment>();
        var container=items.FindItemContainerFor(characterId,SlotType.Equipment,0);
        if(container is not null)
        {
            lock(live?.Inventory?.MutationSyncRoot??container)
                foreach(var item in container.Items.Where(i=>i is not null).OrderBy(i=>i.Slot))
                    AddGear(item.Slot,item.TemplateId,item.Grade);
        }
        else
        {
            // Read only; do not create an equipment container for an offline account.
            using var equipment=connection.CreateCommand();
            equipment.CommandText="SELECT i.slot,i.template_id,i.grade FROM items i JOIN item_containers c ON c.container_id=i.container_id WHERE c.owner_id=@owner AND c.mate_id=0 AND c.slot_type=1 AND i.slot_type=1 ORDER BY i.slot LIMIT 28";
            equipment.Parameters.AddWithValue("@owner",characterId);
            using var rows=equipment.ExecuteReader();
            while(rows.Read())AddGear(rows.GetInt32(0),rows.GetUInt32(1),rows.GetInt32(2));
        }
        return new(summary,gender,experience,honor,vocation,stats.ToArray(),gear.ToArray(),DateTimeOffset.UtcNow);
        void AddGear(int slot,uint templateId,int grade)
        {
            var t=items.GetTemplate(templateId);var entry=catalog?.Find(templateId,language);
            gear.Add(new(slot,((EquipmentItemSlot)slot).ToString(),templateId,entry?.Name??(t is null?$"Item #{templateId}":Name(t,language)),
                entry?.IconId??0,grade,t?.LevelRequirement??0,t?.Level??0));
        }
    }
    public CompanionOverview Overview(uint accountId, string username)
    {
        var online = world.GetAllCharacters();
        var mine = online.Where(c => c.AccountId == accountId).ToDictionary(c => c.Id);
        using var connection = MySQL.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id,name,level,race,ability1,ability2,ability3,money,money2 FROM characters WHERE account_id=@account AND deleted=0 ORDER BY id LIMIT 100";
        command.Parameters.AddWithValue("@account", accountId);
        using var reader = command.ExecuteReader();
        var characters = new List<CompanionCharacter>();
        while (reader.Read())
        {
            var id = reader.GetUInt32(0);mine.TryGetValue(id, out var live);
            characters.Add(new CompanionCharacter(id, live?.Name ?? reader.GetString(1), live?.Level ?? reader.GetInt32(2),
                live?.Race.ToString() ?? ((Race)reader.GetInt32(3)).ToString(),
                live is not null ? $"{Ability((int)live.Ability1)} / {Ability((int)live.Ability2)} / {Ability((int)live.Ability3)}" :
                    $"{Ability(reader.GetInt32(4))} / {Ability(reader.GetInt32(5))} / {Ability(reader.GetInt32(6))}",
                live?.Money ?? reader.GetInt64(7), live?.Money2 ?? reader.GetInt64(8), live is not null, live?.Transform.ZoneId ?? 0));
        }
        var balance = accounts.GetAccountDetails(accountId);
        var zones = WorldIntegration.GetMainWorldZoneStatus?.Invoke() ?? [];
        return new CompanionOverview(username, online.Count, zones.Count(z => z.State == "loaded"), zones.Count,
            auctions.AuctionLots.Values.Count(l => l.Item is not null && l.EndTime > DateTime.UtcNow),
            balance.Labor, balance.LocalLabor, balance.Loyalty, balance.Credits, characters.ToArray());
    }
    private static string Ability(int id) => id switch
    {
        1 => "Battlerage", 2 => "Witchcraft", 3 => "Defense", 4 => "Auramancy", 5 => "Occultism",
        6 => "Archery", 7 => "Sorcery", 8 => "Shadowplay", 9 => "Songcraft", 10 => "Vitalism",
        11 => "Malediction", 12 => "Swiftblade", 13 => "Gunslinger", 14 => "Spelldance", 30 => "—", _ => $"Skillset {id}"
    };
    public static string Category(ItemTemplate t) => t.ImplId switch
    {
        ItemImplEnum.Weapon => "Weapons", ItemImplEnum.Armor or ItemImplEnum.Body => "Armor",
        ItemImplEnum.Accessory => "Accessories", ItemImplEnum.SummonSlave or ItemImplEnum.Shipyard => "Ships & vehicles",
        ItemImplEnum.SummonMate or ItemImplEnum.MateArmor => "Mounts & pets",
        ItemImplEnum.Housing or ItemImplEnum.HousingDecoration => "Housing & decor",
        ItemImplEnum.Crafting or ItemImplEnum.EvolvingMaterial => "Materials",
        ItemImplEnum.Recipe => "Designs", _ => "Other"
    };
    private string Name(ItemTemplate t,string language="en") => catalog?.Name(t.Id,language,
        localization.Get("items", "name", t.Id, t.Name ?? $"Item {t.Id}"))??localization.Get("items", "name", t.Id, t.Name ?? $"Item {t.Id}");
    public CompanionPage<CompanionAuction> Auctions(CompanionQuery query)
    {
        var now = DateTime.UtcNow;
        var rows = auctions.AuctionLots.Values.ToArray().Where(l => l.Item is { Count: > 0 } && l.EndTime > now)
            .Select(l => {
                var item = l.Item;var t = items.GetTemplate(item.TemplateId);
                return new CompanionAuction(l.Id, item.TemplateId, t is null ? $"Item {item.TemplateId}" : Name(t,query.Language),
                    item.Grade, t?.Level ?? 0, t is null ? "Other" : Category(t), item.Count, l.StartMoney, l.BidMoney,
                    l.DirectMoney, l.ClientName, l.ClientId == 2147483000,
                    new DateTimeOffset(DateTime.SpecifyKind(l.PostDate, DateTimeKind.Utc)),
                    new DateTimeOffset(DateTime.SpecifyKind(l.EndTime, DateTimeKind.Utc)), item.Id);
            }).Where(x => Matches(x.Name, x.ItemId, query.Search) && (query.Category == "all" || x.Category == query.Category) &&
                (query.Seller == "all" || (query.Seller == "players" ? !x.IsBot : x.IsBot)));
        rows = query.Sort switch
        {
            "price" => rows.OrderBy(x => x.BuyoutPrice <= 0 ? decimal.MaxValue : (decimal)x.BuyoutPrice / x.Quantity).ThenBy(x => x.Id),
            "ending" => rows.OrderBy(x => x.EndsAt).ThenBy(x => x.Id),
            "name" => rows.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Id),
            _ => rows.OrderByDescending(x => x.PostedAt).ThenByDescending(x => x.Id)
        };
        return Page(rows, query);
    }
    public CompanionPage<CompanionItem> Items(CompanionQuery query) => Page(items.GetAllItems()
        .Select(t => new CompanionItem(t.Id, Name(t), t.Level, t.LevelRequirement, Category(t), t.MaxCount,
            t.BindType.ToString(), t.Sellable, t.Gradable))
        .Where(x => Matches(x.Name, x.Id, query.Search) && (query.Category == "all" || x.Category == query.Category))
        .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Id), query);
    private static bool Matches(string name, uint id, string search) => string.IsNullOrEmpty(search) ||
        name.Contains(search, StringComparison.OrdinalIgnoreCase) || id.ToString() == search;
    private static CompanionPage<T> Page<T>(IEnumerable<T> rows, CompanionQuery query)
    {
        var all = rows.ToArray();var pages = Math.Max(1, (all.Length + query.PageSize - 1) / query.PageSize);
        var page = Math.Min(query.Page, pages);
        return new CompanionPage<T>(all.Skip((page - 1) * query.PageSize).Take(query.PageSize).ToArray(),
            all.Length, page, query.PageSize, DateTimeOffset.UtcNow);
    }
}
