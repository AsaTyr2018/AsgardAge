using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AAEmu.Login.Core.Controllers;
using AAEmu.Login.Core.Services.TwoFactor;
using AAEmu.Login.Models;

namespace AAEmu.Login.Core.Authentication;

/// <summary>One-use, IP-bound launcher challenges. Passwords and derived keys never leave the client.</summary>
public sealed partial class AsgardLauncherChallenges(ILoginController accounts, ITwoFactorService twoFactor, TimeProvider? timeProvider = null,AccountSecurity? security=null)
{
    private sealed record Pending(string Username, string Address, DateTimeOffset Expires, bool Exists,string GameStamp);
    private readonly ConcurrentDictionary<string, Pending> _pending = new(StringComparer.Ordinal);
    private const int MaxPending = 2048;
    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;
    private static string Address(IPAddress ip) => ip.MapToIPv6().ToString();
    private static string B64(ReadOnlySpan<byte> bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public sealed record Challenge(string Nonce, string Salt, int Rounds);

    public async Task<Challenge?> IssueAsync(string? username, IPAddress ip, CancellationToken ct,string gameStamp="")
    {
        if (username is null || !UsernamePattern().IsMatch(username)) return null;
        var now = _clock.GetUtcNow();
        foreach (var item in _pending)
            if (item.Value.Expires <= now) _pending.TryRemove(item.Key, out _);
        if (_pending.Count >= MaxPending) return null;
        var info = await accounts.GetKoreaAuthInfoAsync(username, ct);
        if(gameStamp.Length>0&&(info is null||security is null||!AccountSecurity.SameStamp(gameStamp,await security.Stamp(info.AccountId.Value,ct))))return null;
        var nonce = B64(RandomNumberGenerator.GetBytes(32));
        if (!_pending.TryAdd(nonce, new Pending(username, Address(ip), now.AddMinutes(3), info is not null,gameStamp))) return null;
        // A syntactically valid fake salt keeps the response shape the same for unknown accounts.
        var salt = info?.ChallengeSalt ?? Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
        return new Challenge(nonce, salt, info?.ChallengeRounds ?? 100_000);
    }

    public async Task<AccountId?> ConsumeAsync(string username, string token, IPAddress ip, CancellationToken ct,string secondFactor="")
    {
        var parts = token.Split('.');
        if (parts.Length != 2 || parts[0].Length != 43 || parts[1].Length != 43) return null;
        if (!_pending.TryRemove(parts[0], out var pending)) return null;
        if (!pending.Exists || pending.Expires <= _clock.GetUtcNow() || pending.Username != username || pending.Address != Address(ip)) return null;
        var info = await accounts.GetKoreaAuthInfoAsync(username, ct);
        if (info is null) return null;
        var message = Encoding.UTF8.GetBytes("asgard-launch-v1\n" + username + "\n" + parts[0]);
        var expected = B64(HMACSHA256.HashData(info.ChallengeKeyHash.Span, message));
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(parts[1]))) return null;
        if ((await accounts.CheckBanStatusAsync(info.AccountId, ct)).Banned) return null;
        if(pending.GameStamp.Length>0)
        {
            // Only the authenticated internal bridge can issue these one-use game tickets.
            // Recheck the security fingerprint so a password/MFA change revokes old tickets.
            if(security is null||!AccountSecurity.SameStamp(pending.GameStamp,await security.Stamp(info.AccountId.Value,ct)))return null;
        }
        else
        {
            var required=await twoFactor.GetRequirementsAsync(info.AccountId,ct);
            if(required.RequiresArs||required.RequiresPcCert)return null;
            if(required.RequiresOtp&&(security is null||!await security.VerifyFactor(info.AccountId.Value,secondFactor,ct)))return null;
        }
        return info.AccountId;
    }

    [GeneratedRegex("^[a-zA-Z0-9_]{1,32}$", RegexOptions.CultureInvariant)]
    private static partial Regex UsernamePattern();
}
