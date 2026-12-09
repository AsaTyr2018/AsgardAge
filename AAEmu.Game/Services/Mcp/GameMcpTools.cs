using System.ComponentModel;
using System.Drawing;
using System.Text.Json;
using AAEmu.Commons.Utils.DB;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Teleport;
using ModelContextProtocol.Server;
using NLog;
using AAEmu.Game.Services.Companion;

namespace AAEmu.Game.Services.Mcp;

/// <summary>Bounded server and game-database operations exposed to MCP clients.</summary>
[McpServerToolType]
public sealed class GameMcpTools(IWorldManager world, IAuctionManager auctions, ISaveManager saves, GmTravelService travel = null)
{
    private readonly GmTravelService _travel = travel ?? new GmTravelService(world);
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static string Json(object value) => JsonSerializer.Serialize(value);
    private static int Limit(int limit) => Math.Clamp(limit, 1, 200);

    [McpServerTool, Description("Read the companion's current roadmap, task planning, dependencies and validation status.")]
    public string ProjectStatus() => Json(CompanionProjectStore.Read());

    [McpServerTool, Description("Update an existing project task's status and validation note, with a stale-status guard. Status: Offen, In Arbeit, Testbereit, Erledigt. Does not create tasks or change gameplay.")]
    public string ProjectUpdateTask(string id, string expectedStatus, string status, string validation)
    {
        var result=CompanionProjectStore.Update(id,expectedStatus,status,validation);
        Logger.Info("MCP project task {0}: {1} -> {2}",id,expectedStatus,status);
        return Json(result);
    }

    [McpServerTool, Description("Read an online character's account Loyalty/Credits and refresh both client wallet displays, without granting currency.")]
    public string CharacterWallet(string name)
    {
        var c = OnlineCharacter(name);
        var wallet = AccountManager.Instance.GetAccountDetails(c.AccountId);
        foreach (var character in world.GetAllCharacters().Where(x => x.AccountId == c.AccountId))
        {
            character.BmPoint = wallet.Loyalty;
            character.SendPacket(new SCBmPointPacket(wallet.Loyalty));
            character.SendPacket(new SCICSCashPointPacket(wallet.Credits, wallet.Loyalty));
        }
        return Json(new { c.Id, c.Name, c.AccountId, wallet.Loyalty, wallet.Credits, refreshed = true });
    }

    [McpServerTool, Description("Set account Loyalty for an online character to an absolute target (0..1000000), only if the expected current balance matches. Refreshes the live client. Retries with the same target do not grant twice.")]
    public string CharacterSetLoyalty(string name, int expectedBalance, int balance)
    {
        var c = OnlineCharacter(name);
        var result = LoyaltyAdministration.Set(AccountManager.Instance, c.AccountId, expectedBalance, balance);
        CharacterWallet(name);
        Logger.Info("MCP Loyalty account={0} before={1} after={2} changed={3}", c.AccountId, result.Before, result.After, result.Changed);
        return Json(new { c.Id, c.Name, c.AccountId, result.Before, result.After, result.Changed });
    }

    private Character OnlineCharacter(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 64 || name.Any(char.IsControl))
            throw new ArgumentException("An exact character name is required.", nameof(name));
        return world.GetCharacter(name) ?? throw new InvalidOperationException("Character is not online or was not found.");
    }

    [McpServerTool, Description("Read the live values and location of an online character by exact name.")]
    public string CharacterDetails(string name)
    {
        var c = OnlineCharacter(name);
        var position = c.Transform.World.Position;
        return Json(new { c.Id, c.Name, c.Level, c.Experience, c.Money, c.Money2, c.Hp, c.Mp,
            c.LaborPower, c.AccessLevel, worldInstance = c.Transform.InstanceId,
            worldName = c.ParentWorld?.Template?.Name, zoneKey = c.Transform.ZoneId,
            movementLocked = c.DisabledSetPosition,
            position = new { position.X, position.Y, position.Z, yaw = c.Transform.World.Rotation.Z } });
    }

    [McpServerTool, Description("List developer-map TP aliases, terrain-only candidate coordinates and exact-copy readiness. Does not load worlds or move players.")]
    public string TravelDestinations() => Json(_travel.Destinations());

    [McpServerTool, Description("Prepare one developer world by TP alias without moving any player. Poll this tool until ready; never queues a teleport. Unload the previous preview before choosing another world.")]
    public string TravelPrepare(string alias) => Json(_travel.Prepare(alias));

    [McpServerTool, Description("Stop and remove the MCP-created developer preview only when no player occupies or enters it. Does not unload normal worlds or erase return checkpoints.")]
    public string TravelUnload() => Json(_travel.Unload());

    [McpServerTool, Description("Capture a durable return position for an online character. Existing points are preserved unless replace=true; replacement from a developer preview is refused.")]
    public string CharacterTravelCheckpoint(string name, bool replace = false) => Json(_travel.Checkpoint(OnlineCharacter(name), replace));

    [McpServerTool, Description("Teleport an online character to a prepared developer-map alias, preserving the initial return point. Cold/not-ready worlds return without movement; poll travel_prepare and retry. Terrain candidates require in-game acceptance.")]
    public string CharacterTravel(string name, string alias) => Json(_travel.Travel(OnlineCharacter(name), alias));

    [McpServerTool, Description("Teleport an online character across worlds using an exact world name, native zone key and coordinates. Requires an unambiguous public world and its exact loaded native copy. Only catalogued developer worlds may be created. Initial return checkpoint is preserved; rememberReturn=false is for explicit recovery.")]
    public string CharacterTeleportWorld(string name, string worldName, uint zoneKey, float x, float y, float z, float yaw = 0, bool rememberReturn = true) =>
        Json(_travel.Teleport(OnlineCharacter(name), worldName, zoneKey, new(x, y, z, yaw), rememberReturn));

    [McpServerTool, Description("Return an online character to their persisted initial travel checkpoint. Never replaces it; unavailable original copies are refused. Cold main-world zones are requested without moving the player; poll server_zones and retry. Public system instances use normal entry spawn.")]
    public string CharacterTravelReturn(string name) => Json(_travel.Return(OnlineCharacter(name)));

    [McpServerTool, Description("List an online character's carried inventory, including item IDs, template IDs, slots, quantities and grades.")]
    public string CharacterInventory(string name)
    {
        var c = OnlineCharacter(name);
        return Json(c.Inventory.Bag.Items.OrderBy(item => item.Slot)
            .Select(item => new { item.Id, item.TemplateId, item.Slot, item.Count, item.Grade }).ToArray());
    }

    [McpServerTool, Description("Grant positive XP to an online character using the game's normal experience mechanism; server XP rate applies.")]
    public string CharacterGrantXp(string name, int amount)
    {
        if (amount <= 0 || amount > 1_000_000)
            throw new ArgumentOutOfRangeException(nameof(amount), "XP must be between 1 and 1000000.");
        var c = OnlineCharacter(name);
        var scaled = amount * (double)AppConfiguration.Instance.World.ExpRate;
        if (!double.IsFinite(scaled) || scaled < 0 || scaled > int.MaxValue - (long)c.Experience)
            throw new InvalidOperationException("XP amount and configured rate would overflow.");
        var before = c.Experience;
        c.AddExp(amount, true);
        Logger.Info("MCP granted XP to character {0}: requested {1}, experience {2} -> {3}", c.Id, amount, before, c.Experience);
        return Json(new { c.Id, c.Name, before, c.Experience, c.Level, saved = false });
    }

    [McpServerTool, Description("Raise an online character to the target level using unscaled XP; never lowers level. Gameplay XP multipliers do not apply.")]
    public string CharacterRaiseLevel(string name, byte level)
    {
        if (level < 2) throw new ArgumentOutOfRangeException(nameof(level));
        var c = OnlineCharacter(name);
        var exp = ExperienceManager.Instance;
        if (level > exp.MaxPlayerLevel || level <= c.Level)
            throw new ArgumentOutOfRangeException(nameof(level), "Target must exceed current level and not exceed the server limit.");
        var required = exp.GetExpNeededToGivenLevel(c.Experience, level);
        if (required <= 0 || required > int.MaxValue - (long)c.Experience)
            throw new InvalidOperationException("XP calculation is invalid or would overflow.");
        var before = c.Level;
        c.AddUnscaledExp(required, true);
        Logger.Info("MCP raised character {0} toward level {1}: {2} -> {3}", c.Id, level, before, c.Level);
        return Json(new { c.Id, c.Name, before, targetLevel = level, c.Level, c.Experience, saved = false });
    }

    [McpServerTool, Description("Set an online character's carried money in copper; the difference must fit in a signed 32-bit amount.")]
    public string CharacterSetMoney(string name, long copper)
    {
        if (copper < 0) throw new ArgumentOutOfRangeException(nameof(copper));
        var c = OnlineCharacter(name);
        var before = c.Money;
        if (before < 0) throw new InvalidOperationException("Character has an invalid negative money balance.");
        var delta = copper - before;
        if (delta < int.MinValue || delta > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(copper), "Money change is too large for one operation.");
        if (delta != 0)
        {
            c.Money = copper;
            c.SendPacket(new SCItemTaskSuccessPacket(ItemTaskType.Gm, [new MoneyChange((int)delta)], []));
        }
        Logger.Info("MCP set carried money for character {0}: {1} -> {2} copper", c.Id, before, c.Money);
        return Json(new { c.Id, c.Name, before, copper = c.Money, saved = false });
    }

    [McpServerTool, Description("Give an item to an online character using existing inventory mechanics; trade packs are not supported.")]
    public string CharacterGiveItem(string name, uint templateId, int amount = 1, byte grade = 0)
    {
        if (templateId == 0) throw new ArgumentOutOfRangeException(nameof(templateId));
        if (amount < 1 || amount > 1000) throw new ArgumentOutOfRangeException(nameof(amount));
        if (grade > (byte)ItemGrade.Mythic) throw new ArgumentOutOfRangeException(nameof(grade));
        var c = OnlineCharacter(name);
        var items = ItemManager.Instance;
        if (items.GetTemplate(templateId) == null) throw new ArgumentException("Item template not found.", nameof(templateId));
        if (items.IsAutoEquipTradePack(templateId)) throw new InvalidOperationException("Trade packs are not supported by this tool.");
        if (!c.Inventory.Bag.AcquireDefaultItem(ItemTaskType.Gm, templateId, amount, grade))
            throw new InvalidOperationException("Item creation failed; check inventory space and item constraints.");
        Logger.Info("MCP gave character {0} item {1}, amount {2}, grade {3}", c.Id, templateId, amount, grade);
        return Json(new { c.Id, c.Name, templateId, amount, grade, saved = false });
    }

    [McpServerTool, Description("Request an online character teleport in their current world instance. A cold destination is requested but no teleport occurs until it is loaded; poll server_zones and retry. The client must acknowledge movement.")]
    public string CharacterTeleport(string name, float x, float y, float z, float yaw = 0)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z) || !float.IsFinite(yaw) ||
            Math.Abs(x) > 1_000_000 || Math.Abs(y) > 1_000_000 || Math.Abs(z) > 1_000_000 || Math.Abs(yaw) > 100)
            throw new ArgumentOutOfRangeException(nameof(x), "Coordinates or rotation are invalid.");
        var c = OnlineCharacter(name);
        var targetWorld = c.ParentWorld ?? throw new InvalidOperationException("Character has no active world.");
        var targetZone = world.GetZoneId(targetWorld.Template, x, y);
        if (targetZone == 0)
            throw new InvalidOperationException("Destination zone is unknown.");
        var isMainWorld = targetWorld.Template.Name == "main_world";
        var loaded = isMainWorld
            ? WorldIntegration.IsZoneLoaded?.Invoke(targetZone) == true
            : WorldIntegration.IsZoneInstanceLoaded?.Invoke(targetZone, targetWorld.Id) == true;
        if (WorldIntegration.ZoneAuthority && !loaded)
        {
            var requested = isMainWorld && WorldIntegration.RequestMainWorldZone?.Invoke(targetZone) == true;
            throw new InvalidOperationException(requested
                ? "Destination host requested; no teleport performed. Poll server_zones until loaded, then retry."
                : "Destination zone is unavailable or the host budget is full; no teleport performed.");
        }
        if (!SkillTeleportLanding.TryApplyToWorld(c, targetWorld, targetZone, x, y, z, yaw, TeleportReason.Gm))
            throw new InvalidOperationException("The world or zone rejected the teleport.");
        Logger.Info("MCP requested teleport of character {0} to {1},{2},{3}", c.Id, x, y, z);
        return Json(new { c.Id, c.Name, requested = true, x, y, z, yaw, targetZone, worldInstance = c.Transform.InstanceId, saved = false });
    }

    [McpServerTool, Description("Set an online character's personal access level, 0 to 100. Account-level access may still grant higher effective privileges.")]
    public string CharacterSetAccessLevel(string name, int level)
    {
        if (level < 0 || level > 100) throw new ArgumentOutOfRangeException(nameof(level));
        var c = OnlineCharacter(name);
        var before = c.AccessLevel;
        c.AccessLevel = level;
        Logger.Warn("MCP changed character {0} access level: {1} -> {2}", c.Id, before, level);
        return Json(new { c.Id, c.Name, before, characterAccessLevel = c.AccessLevel, saved = false,
            note = "Account access may grant a higher effective level." });
    }

    [McpServerTool, Description("Get game server uptime, online player count and loaded world count.")]
    public string ServerStatus() => Json(new
    {
        uptimeSeconds = (long)GameService.TimeSinceStart.TotalSeconds,
        onlinePlayers = world.GetAllCharacters().Count,
        loadedWorlds = world.GetWorlds().Length
    });

    [McpServerTool, Description("List all configured on-demand open-world zones and currently connected zone authorities. Available is distinct from loaded.")]
    public string ServerZones() => Json(new
    {
        mainWorld = WorldIntegration.GetMainWorldZoneStatus?.Invoke() ?? [],
        connected = WorldIntegration.GetZoneConnectionStatus?.Invoke() ?? []
    });

    [McpServerTool, Description("Request startup of a catalogued open-world zone within the configured host budget. Returns immediately; poll server_zones for ZoneLoaded. Never bypasses host validation.")]
    public string ZoneLoad(uint zoneId) => Json(new
    {
        zoneId,
        requested = WorldIntegration.RequestMainWorldZone?.Invoke(zoneId) == true,
        loaded = WorldIntegration.IsZoneLoaded?.Invoke(zoneId) == true
    });

    [McpServerTool, Description("List currently online player characters, limited to 200.")]
    public string OnlinePlayers([Description("Maximum number of entries, 1 to 200.")] int limit = 50) =>
        Json(world.GetAllCharacters().Take(Limit(limit)).Select(c => new { c.Id, c.Name, c.Level }));

    [McpServerTool, Description("List currently loaded auction lots, limited to 200.")]
    public string AuctionList([Description("Maximum number of entries, 1 to 200.")] int limit = 50) =>
        Json(auctions.AuctionLots.Values.OrderBy(x => x.Id).Take(Limit(limit)).Select(x => new
        {
            x.Id, itemTemplateId = x.Item?.TemplateId, quantity = x.Item?.Count,
            seller = x.ClientName, startPrice = x.StartMoney, buyoutPrice = x.DirectMoney,
            x.BidMoney, x.EndTime
        }));

    [McpServerTool, Description("Check the game MySQL connection and report its database and server version.")]
    public string DatabaseStatus()
    {
        using var connection = MySQL.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT DATABASE(), VERSION()";
        using var reader = command.ExecuteReader();
        reader.Read();
        return Json(new { database = reader.GetString(0), version = reader.GetString(1) });
    }

    [McpServerTool, Description("List tables in the configured game database with estimated row counts.")]
    public string DatabaseTables()
    {
        using var connection = MySQL.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT TABLE_NAME, TABLE_ROWS FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() ORDER BY TABLE_NAME LIMIT 500";
        using var reader = command.ExecuteReader();
        var result = new List<object>();
        while (reader.Read())
            result.Add(new { name = reader.GetString(0), estimatedRows = reader.IsDBNull(1) ? (long?)null : reader.GetInt64(1) });
        return Json(result);
    }

    [McpServerTool, Description("Search non-deleted characters in the game database by exact name or list up to 200 characters.")]
    public string Characters([Description("Optional exact character name.")] string name = "", [Description("Maximum number of entries, 1 to 200.")] int limit = 50)
    {
        using var connection = MySQL.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name, level, account_id FROM characters WHERE deleted = 0 AND (@name = '' OR name = @name) ORDER BY id LIMIT @limit";
        command.Parameters.AddWithValue("@name", name ?? "");
        command.Parameters.AddWithValue("@limit", Limit(limit));
        using var reader = command.ExecuteReader();
        var result = new List<object>();
        while (reader.Read())
            result.Add(new { id = reader.GetUInt32(0), name = reader.GetString(1), level = reader.GetUInt32(2), accountId = reader.GetUInt32(3) });
        return Json(result);
    }

    [McpServerTool, Description("Save current game state using the game server's existing save manager.")]
    public string SaveWorld()
    {
        var saved = saves.DoSave();
        Logger.Info("MCP requested a world save; success: {0}", saved);
        return Json(new { saved });
    }

    [McpServerTool, Description("Broadcast a short notice to online players.")]
    public string Announce([Description("Notice text, 1 to 250 characters.")] string message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > 250 || message.Any(char.IsControl))
            throw new ArgumentException("Message must contain 1 to 250 printable characters.", nameof(message));
        world.BroadcastPacketToServer(new SCNoticeMessagePacket(3, Color.Lime, 5000, message));
        Logger.Info("MCP broadcast a server notice ({0} characters)", message.Length);
        return Json(new { sent = true });
    }
}
