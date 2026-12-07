using System.Net;
using AAEmu.Login.Core.Network.Connections;
using AAEmu.Login.Core.PacketHandlers.C2L;

namespace AAEmu.Login.Core.Authentication;

public sealed class AsgardPassportAuthFlow(AsgardLauncherChallenges challenges, string username, string token, IPAddress ip) : IAuthenticationFlow
{
    public async Task<AuthFlowResult> StartAsync(ILoginClient client, CancellationToken cancellationToken)
    {
        var id = await challenges.ConsumeAsync(username, token, ip, cancellationToken);
        return id is { } account ? new AuthFlowResult.Success(account, username) : new AuthFlowResult.Denied(LoginDeniedReason.BadAccount);
    }
}
