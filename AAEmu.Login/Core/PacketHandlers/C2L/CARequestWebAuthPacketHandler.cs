using System.Text.Json;
using AAEmu.Login.Core.Authentication;
using AAEmu.Login.Core.Network.Connections;
using AAEmu.Login.Core.Packets.C2L;

namespace AAEmu.Login.Core.PacketHandlers.C2L;

/// <summary>
/// Handles the <see cref="CARequestWebAuthPacket"/> sent by clients launched in web/launcher
/// auth mode (passport flow).
/// </summary>
/// <remarks>
/// The client sends its launcher passport as a JSON blob in the <c>auth</c> field, e.g.
/// <c>{"source":"launcher","strUserToken":"...","StrUserName":"test","serverId":"1",...}</c>.
/// Asgard accepts only a valid, one-use launcher proof. Upstream-style unverified
/// tokens are denied. Clients launched normally send <see cref="CARequestAuthPacket"/>.
/// </remarks>
public class CARequestWebAuthPacketHandler(AsgardLauncherChallenges challenges)
    : ILoginPacketHandler<CARequestWebAuthPacket>
{
    public async Task Execute(CARequestWebAuthPacket packet, ILoginSession session,
        CancellationToken cancellationToken)
    {
        var (account, token) = ExtractCredentials(packet.Auth);
        var flow = new AsgardPassportAuthFlow(challenges, account, token, session.Connection.Ip);
        await session.AuthenticateAsync(flow, cancellationToken);
    }

    /// <summary>
    /// Extracts the account name and proof from the launcher passport JSON.
    /// </summary>
    private static (string Account, string Token) ExtractCredentials(string? auth)
    {
        if (string.IsNullOrWhiteSpace(auth))
            return (string.Empty, string.Empty);

        try
        {
            using var doc = JsonDocument.Parse(auth);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("StrUserName", out var name)
                && name.ValueKind == JsonValueKind.String
                && doc.RootElement.TryGetProperty("strUserToken", out var token)
                && token.ValueKind == JsonValueKind.String)
            {
                return (name.GetString() ?? string.Empty, token.GetString() ?? string.Empty);
            }
        }
        catch (JsonException)
        {
            // Not JSON — caller falls back to treating the raw value as the account name.
        }

        return (string.Empty, string.Empty);
    }
}
