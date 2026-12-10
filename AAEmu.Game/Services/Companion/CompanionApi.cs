using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.RateLimiting;
using AAEmu.Game.Models;
using Asgard.Companion;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;

namespace AAEmu.Game.Services.Companion;

public sealed class CompanionApi(ICompanionLoginGateway login, ICompanionData data,
    AppConfiguration config, CompanionSessions sessions = null, ICompanionTrading trading = null,
    ICompanionWorldData atlas = null, CompanionItemCatalog catalog = null)
{
    private readonly CompanionSessions _sessions = sessions ?? new();
    public static void ConfigureServices(IServiceCollection services) => services.AddRateLimiter(o =>
    {
        o.RejectionStatusCode = 429;
        o.AddPolicy("companion-auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
            ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ =>
                new FixedWindowRateLimiterOptions { PermitLimit = 12, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        o.AddPolicy("companion-registration",ctx=>RateLimitPartition.GetFixedWindowLimiter(
            ctx.Connection.RemoteIpAddress?.ToString()??"unknown",_=>
                new FixedWindowRateLimiterOptions{PermitLimit=6,Window=TimeSpan.FromMinutes(1),QueueLimit=0}));
    });
    public async Task<bool> Authorize(HttpContext ctx)
    {
        if (!ctx.Request.Path.StartsWithSegments("/companion")) return false;
        ctx.Response.Headers.CacheControl = "no-store";
        ctx.Response.Headers.XContentTypeOptions = "nosniff";
        var path = ctx.Request.Path.Value;
        if (ctx.Request.Method == "POST" && path is "/companion/challenge" or "/companion/login" or
            "/companion/register" or "/companion/register/verify") return true;
        var auth = ctx.Request.Headers.Authorization.ToString();
        var token = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth[7..] : "";
        var identity = _sessions.Find(token, ctx.Connection.RemoteIpAddress);
        if (identity is null) { ctx.Response.StatusCode = 401;return true; }
        try
        {
            if(!await login.ValidateSession(identity.AccountId,identity.Stamp,ctx.Connection.RemoteIpAddress,ctx.RequestAborted))
            {_sessions.Revoke(token);ctx.Response.StatusCode=401;return true;}
        }
        catch(Exception ex) when(ex is HttpRequestException or OperationCanceledException)
        {ctx.Response.StatusCode=401;return true;}
        ctx.Items[typeof(CompanionSessions.Identity)] = identity;
        return true;
    }
    public void Map(WebApplication app)
    {
        app.MapPost("/companion/register",async(CompanionRegistration request,HttpContext ctx)=>
        {
            if(request.Username?.Length is not (>=3 and <=32)||request.Email?.Length>128||request.Password?.Length>128)
                return Results.BadRequest();
            try{return Results.Ok(await login.Register(request,ctx.Connection.RemoteIpAddress,ctx.RequestAborted));}
            catch(Exception ex) when(ex is HttpRequestException or OperationCanceledException)
            {return Results.Ok(new CompanionRegistrationResult(false,"Registration is currently unavailable."));}
        }).RequireRateLimiting("companion-registration");
        app.MapPost("/companion/register/verify",async(CompanionRegistrationConfirmation request,HttpContext ctx)=>
        {
            if(request.RegistrationId?.Length!=64||request.Code?.Length!=8)return Results.BadRequest();
            try{return Results.Ok(await login.VerifyRegistration(request,ctx.Connection.RemoteIpAddress,ctx.RequestAborted));}
            catch(Exception ex) when(ex is HttpRequestException or OperationCanceledException)
            {return Results.Ok(new CompanionRegistrationResult(false,"Registration is currently unavailable."));}
        }).RequireRateLimiting("companion-registration");
        app.MapPost("/companion/challenge", async (ChallengeRequest request, HttpContext ctx) =>
        {
            if (!ValidUser(request.Username)) return Results.BadRequest();
            var c = await login.Challenge(request.Username, ctx.Connection.RemoteIpAddress, ctx.RequestAborted);
            return c is null ? Results.Unauthorized() : Results.Ok(c);
        }).RequireRateLimiting("companion-auth");
        app.MapPost("/companion/login", async (CompanionLogin request, HttpContext ctx) =>
        {
            if (!ValidUser(request.Username) || request.Proof?.Length != 87 || request.SecondFactor?.Length>40) return Results.Unauthorized();
            var identity = await login.AuthenticateSession(request, ctx.Connection.RemoteIpAddress, ctx.RequestAborted);
            return identity is null||identity.AccountId==0 ? Results.Unauthorized() : Results.Ok(_sessions.Create(identity.AccountId, request.Username, ctx.Connection.RemoteIpAddress,identity.Stamp));
        }).RequireRateLimiting("companion-auth");
        app.MapPost("/companion/logout", (HttpContext ctx) =>
        { _sessions.Revoke(ctx.Request.Headers.Authorization.ToString()[7..]);return Results.NoContent(); });
        app.MapPost("/companion/launch", async (HttpContext ctx) =>
        {
            var identity = Identity(ctx);
            var token = await login.LaunchAuthorized(identity.AccountId, identity.Username,identity.Stamp, ctx.Connection.RemoteIpAddress, ctx.RequestAborted);
            return token is null ? Results.Unauthorized() : Results.Ok(new CompanionLaunch(token, identity.Username,
                config.Companion.LoginHost, config.Companion.LoginPort, config.Id));
        }).RequireRateLimiting("companion-auth");
        app.MapGet("/companion/security",async(HttpContext ctx)=>
        {var i=Identity(ctx);return Results.Ok(await login.SecurityStatus(i.AccountId,i.Stamp,ctx.Connection.RemoteIpAddress,ctx.RequestAborted));});
        app.MapPost("/companion/security/{operation}",async(string operation,CompanionSecurityRequest request,HttpContext ctx)=>
        {
            if(operation is not ("password" or "mfa-start" or "mfa-enable" or "mfa-disable" or "mfa-recovery")||
               request.CurrentPassword?.Length is not (>=1 and <=256)||request.NewPassword?.Length>128||request.Code?.Length>40)return Results.BadRequest();
            var i=Identity(ctx);var result=await login.SecurityChange(i.AccountId,i.Stamp,operation,request,ctx.Connection.RemoteIpAddress,ctx.RequestAborted);
            if(result is null)return Results.Unauthorized();
            if(result.Result.Success)_sessions.RefreshStamp(ctx.Request.Headers.Authorization.ToString()[7..],i,result.Stamp);
            return Results.Ok(result.Result);
        }).RequireRateLimiting("companion-auth");
        app.MapGet("/companion/me", (HttpContext ctx) => Results.Ok(data.Overview(Identity(ctx).AccountId, Identity(ctx).Username)));
        app.MapGet("/companion/characters/{id}", (uint id,HttpContext ctx) => Language(ctx) is not { } language ? Results.BadRequest() :
            data.Character(Identity(ctx).AccountId,id,language) is { } character ? Results.Ok(character) : Results.NotFound());
        app.MapGet("/companion/auctions", (HttpContext ctx) =>
        {
            var query = Query(ctx);if (query is null) return Results.BadRequest();
            var page = data.Auctions(query);
            // CheckedAt is intentionally excluded so unchanged pages can return 304.
            var etag = '"' + Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { page.Entries, page.Total, page.Page }))) + '"';
            ctx.Response.Headers.ETag = etag;
            return ctx.Request.Headers.IfNoneMatch.ToString() == etag ? Results.StatusCode(304) : Results.Ok(page);
        });
        app.MapGet("/companion/items", (HttpContext ctx) => Query(ctx) is { } q ? Results.Ok(catalog?.Items(q) ?? data.Items(q)) : Results.BadRequest());
        app.MapGet("/companion/items/{id}", (uint id,HttpContext ctx) => Language(ctx) is not { } language ? Results.BadRequest() :
            catalog?.Detail(id,language) is { } detail ? Results.Ok(detail) : Results.NotFound());
        app.MapGet("/companion/icons/{id}", (uint id) => catalog?.Icon(id) is { } file ? Results.File(file,"image/png") : Results.NotFound());
        app.MapGet("/companion/maps", () => atlas is null ? Results.NotFound() : Results.Ok(atlas.Atlas()));
        app.MapGet("/companion/resources", () => atlas?.Resources() is { } resources ? Results.Ok(resources) : Results.NotFound());
        app.MapGet("/companion/maps/live", (HttpContext ctx) => atlas is null ? Results.NotFound() : Results.Ok(atlas.Live(Identity(ctx).AccountId)));
        app.MapGet("/companion/maps/{key}/image", (string key) => atlas?.Image(key) is { } file ? Results.File(file, "image/png") : Results.NotFound());
        app.MapGet("/companion/project", (HttpContext ctx) => Language(ctx) is not { } language ? Results.BadRequest() :
            atlas is null ? Results.NotFound() : Results.Ok(CompanionProjectPresentation.Display(atlas.Project(),language)));
        app.MapPost("/companion/trade", (CompanionTradeRequest request, HttpContext ctx) => trading is null ?
            Results.NotFound() : Results.Ok(trading.Trade(Identity(ctx).AccountId, request))).RequireRateLimiting("companion-auth");
    }
    public sealed record ChallengeRequest(string Username);
    private static CompanionSessions.Identity Identity(HttpContext ctx) => (CompanionSessions.Identity)ctx.Items[typeof(CompanionSessions.Identity)];
    private static bool ValidUser(string user) => user?.Length is >= 1 and <= 32 && user.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
    private static string Language(HttpContext ctx)=>ctx.Request.Query["lang"].ToString() switch{"" or "en"=>"en","de"=>"de",_=>null};
    private static CompanionQuery Query(HttpContext ctx)
    {
        var q = ctx.Request.Query;var search = q["q"].ToString().Trim();
        if (search.Length > 80 || search.Any(char.IsControl)) return null;
        var page = 1;var size = 100;
        if ((q.ContainsKey("page") && !int.TryParse(q["page"], out page)) ||
            (q.ContainsKey("size") && !int.TryParse(q["size"], out size)) || page is < 1 or > 10000 || size is < 1 or > 100) return null;
        var seller = q["seller"].ToString();if (seller == "") seller = "all";
        var sort = q["sort"].ToString();if (sort == "") sort = "newest";
        var category = q["category"].ToString();if (category == "") category = "all";
        category=category switch {"Waffen"=>"Weapons","Rüstung"=>"Armor","Schmuck"=>"Accessories",
            "Schiffe & Fahrzeuge"=>"Ships & vehicles","Reittiere & Begleiter"=>"Mounts & pets",
            "Wohnen & Dekoration"=>"Housing & decor","Materialien"=>"Materials","Rezepte"=>"Designs","Sonstiges"=>"Other",_=>category};
        if (seller is not ("all" or "players" or "bots") || sort is not ("newest" or "price" or "ending" or "name") || category.Length > 50) return null;
        if ((q.ContainsKey("craftable") && !bool.TryParse(q["craftable"],out _)) ||
            (q.ContainsKey("internal") && !bool.TryParse(q["internal"],out _))) return null;
        var language=Language(ctx);if(language is null)return null;
        return new CompanionQuery(search, page, size, seller, sort, category,
            q["craftable"]=="true",q["internal"]=="true",language);
    }
}
