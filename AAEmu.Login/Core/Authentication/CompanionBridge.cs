using System.Net;
using System.Security.Cryptography;
using System.Text;
using AAEmu.Login.Core.Controllers;
using AAEmu.Login.Models;
using Asgard.Companion;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace AAEmu.Login.Core.Authentication;

/// <summary>Authenticated loopback bridge; player HTTPS/session handling belongs to World.</summary>
public static class CompanionBridge
{
    public sealed record Request(string Operation, string Username, string Address, string Proof = "", uint AccountId = 0,
        CompanionRegistration? Registration = null, CompanionRegistrationConfirmation? Confirmation = null,
        string SecondFactor = "",string Stamp = "",string SecurityOperation = "",CompanionSecurityRequest? Security = null);

    public static bool IsAllowed(IPAddress remote, string authorization, string secret)
    {
        return remote is not null && IPAddress.IsLoopback(remote) && !string.IsNullOrEmpty(secret) &&
            CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes("Bearer " + secret)),
                SHA256.HashData(Encoding.UTF8.GetBytes(authorization)));
    }

    public static void Map(WebApplication app, int port)
    {
        app.MapPost("/asgard/internal/companion", async (Request request, HttpContext ctx,
            AsgardLauncherChallenges challenges, ILoginController accounts, IOptions<AppConfiguration> options,
            AccountRegistration registration,AccountSecurity security) =>
        {
            if (ctx.Connection.LocalPort != port || ctx.Request.Headers.ContainsKey("Origin") ||
                !IsAllowed(ctx.Connection.RemoteIpAddress, ctx.Request.Headers.Authorization.ToString(), options.Value.SecretKey))
                return Results.NotFound();
            ctx.Response.Headers.CacheControl = "no-store";
            if (!IPAddress.TryParse(request.Address, out var address) || request.Username?.Length is not (>= 1 and <= 32))
                return Results.BadRequest();
            switch (request.Operation)
            {
                case "register":
                    return request.Registration is null ? Results.BadRequest() :
                        Results.Ok(await registration.Start(request.Registration,address,ctx.RequestAborted));
                case "verify-registration":
                    return request.Confirmation is null ? Results.BadRequest() :
                        Results.Ok(await registration.Confirm(request.Confirmation,ctx.RequestAborted));
                case "challenge":
                    var challenge = await challenges.IssueAsync(request.Username, address, ctx.RequestAborted);
                    return challenge is null ? Results.BadRequest() : Results.Ok(challenge);
                case "authenticate":
                    if (request.Proof is null || request.Proof.Length > 100||request.SecondFactor?.Length>40) return Results.BadRequest();
                    var before=await accounts.GetKoreaAuthInfoAsync(request.Username,ctx.RequestAborted);
                    if(before is null)return Results.Unauthorized();
                    var stamp=await security.Stamp(before.AccountId.Value,ctx.RequestAborted);
                    if(stamp is null)return Results.Unauthorized();
                    var id = await challenges.ConsumeAsync(request.Username, request.Proof, address, ctx.RequestAborted,request.SecondFactor??"");
                    return id is null||!AccountSecurity.SameStamp(stamp,await security.Stamp(id.Value.Value,ctx.RequestAborted)) ?
                        Results.Unauthorized() : Results.Ok(new { accountId = id.Value.Value,stamp });
                case "validate-session":
                    return Results.Ok(AccountSecurity.SameStamp(request.Stamp,await security.Stamp(request.AccountId,ctx.RequestAborted)));
                case "security-status":
                case "security-change":
                    if(!AccountSecurity.SameStamp(request.Stamp,await security.Stamp(request.AccountId,ctx.RequestAborted)))return Results.Unauthorized();
                    if(request.Operation=="security-status")return Results.Ok(await security.Status(request.AccountId,ctx.RequestAborted));
                    if(request.Security is null||request.Security.CurrentPassword?.Length>256||request.Security.NewPassword?.Length>128||request.Security.Code?.Length>40)return Results.BadRequest();
                    return Results.Ok(await security.Change(request.AccountId,request.SecurityOperation,request.Security,ctx.RequestAborted));
                case "launch":
                    var info = await accounts.GetKoreaAuthInfoAsync(request.Username, ctx.RequestAborted);
                    if (info is null || info.AccountId.Value != request.AccountId) return Results.Unauthorized();
                    if(!AccountSecurity.SameStamp(request.Stamp,await security.Stamp(request.AccountId,ctx.RequestAborted)))return Results.Unauthorized();
                    var next = await challenges.IssueAsync(request.Username, address, ctx.RequestAborted,request.Stamp);
                    if (next is null) return Results.StatusCode(503);
                    var message = Encoding.UTF8.GetBytes("asgard-launch-v1\n" + request.Username + "\n" + next.Nonce);
                    var proof = Convert.ToBase64String(HMACSHA256.HashData(info.ChallengeKeyHash.Span, message))
                        .TrimEnd('=').Replace('+', '-').Replace('/', '_');
                    // The ordinary game login consumes this token and rechecks bans/2FA.
                    return Results.Ok(new { token = next.Nonce + "." + proof });
                default: return Results.BadRequest();
            }
        });
    }
}
