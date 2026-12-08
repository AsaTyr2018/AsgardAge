using System.Net;
using System.Security.Cryptography;
using System.Text;
using AAEmu.Login.Core.Controllers;
using AAEmu.Login.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace AAEmu.Login.Core.Authentication;

/// <summary>Authenticated loopback bridge; player HTTPS/session handling belongs to World.</summary>
public static class CompanionBridge
{
    public sealed record Request(string Operation, string Username, string Address, string Proof = "", uint AccountId = 0);

    public static bool IsAllowed(IPAddress remote, string authorization, string secret)
    {
        return remote is not null && IPAddress.IsLoopback(remote) && !string.IsNullOrEmpty(secret) &&
            CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes("Bearer " + secret)),
                SHA256.HashData(Encoding.UTF8.GetBytes(authorization)));
    }

    public static void Map(WebApplication app, int port)
    {
        app.MapPost("/asgard/internal/companion", async (Request request, HttpContext ctx,
            AsgardLauncherChallenges challenges, ILoginController accounts, IOptions<AppConfiguration> options) =>
        {
            if (ctx.Connection.LocalPort != port || ctx.Request.Headers.ContainsKey("Origin") ||
                !IsAllowed(ctx.Connection.RemoteIpAddress, ctx.Request.Headers.Authorization.ToString(), options.Value.SecretKey))
                return Results.NotFound();
            ctx.Response.Headers.CacheControl = "no-store";
            if (!IPAddress.TryParse(request.Address, out var address) || request.Username?.Length is not (>= 1 and <= 32))
                return Results.BadRequest();
            switch (request.Operation)
            {
                case "challenge":
                    var challenge = await challenges.IssueAsync(request.Username, address, ctx.RequestAborted);
                    return challenge is null ? Results.BadRequest() : Results.Ok(challenge);
                case "authenticate":
                    if (request.Proof is null || request.Proof.Length > 100) return Results.BadRequest();
                    var id = await challenges.ConsumeAsync(request.Username, request.Proof, address, ctx.RequestAborted);
                    return id is null ? Results.Unauthorized() : Results.Ok(new { accountId = id.Value.Value });
                case "launch":
                    var info = await accounts.GetKoreaAuthInfoAsync(request.Username, ctx.RequestAborted);
                    if (info is null || info.AccountId.Value != request.AccountId) return Results.Unauthorized();
                    var next = await challenges.IssueAsync(request.Username, address, ctx.RequestAborted);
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
