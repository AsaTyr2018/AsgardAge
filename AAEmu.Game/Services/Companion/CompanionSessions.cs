using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Asgard.Companion;

namespace AAEmu.Game.Services.Companion;

public sealed class CompanionSessions(TimeProvider clock = null)
{
    public sealed record Identity(uint AccountId, string Username, string Address, DateTimeOffset ExpiresAt,string Stamp = "");
    private readonly ConcurrentDictionary<string, Identity> _sessions = new();
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private static string Key(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    public CompanionSession Create(uint accountId, string username, IPAddress address,string stamp="")
    {
        foreach (var row in _sessions.Where(x => x.Value.ExpiresAt <= _clock.GetUtcNow())) _sessions.TryRemove(row.Key, out _);
        if (accountId == 0 || _sessions.Count >= 2048) throw new InvalidOperationException("Session capacity reached");
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var expiry = _clock.GetUtcNow().AddHours(8);
        _sessions[Key(token)] = new Identity(accountId, username, address.MapToIPv6().ToString(), expiry,stamp);
        return new CompanionSession(token, username, expiry);
    }
    public Identity Find(string token, IPAddress address)
    {
        if (token?.Length != 64 || address is null || !_sessions.TryGetValue(Key(token), out var identity)) return null;
        if (identity.ExpiresAt <= _clock.GetUtcNow()) { _sessions.TryRemove(Key(token), out _); return null; }
        return identity.Address == address.MapToIPv6().ToString() ? identity : null;
    }
    public void Revoke(string token) { if (token?.Length == 64) _sessions.TryRemove(Key(token), out _); }
    public void RefreshStamp(string token,Identity previous,string stamp)
    {if(token.Length==64&&stamp.Length==64)_sessions.TryUpdate(Key(token),previous with{Stamp=stamp},previous);}
}
