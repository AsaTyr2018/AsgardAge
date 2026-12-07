using System.Net;
using AAEmu.Login.Core.Controllers;
using AAEmu.Login.Core.Network.Connections;
using AAEmu.Login.Core.PacketHandlers.C2L;

namespace AAEmu.Login.Core.Authentication;

/// <summary>
/// Denies launcher passport authentication until a verified token issuer is available.
/// The upstream passport flow accepted a client-supplied account name without checking
/// its token, which would otherwise let a client impersonate an existing account.
/// </summary>
public class TokenAuthFlow : IAuthenticationFlow
{
    public TokenAuthFlow(ILoginController loginController, string username, IPAddress clientIp)
    {
    }

    public Task<AuthFlowResult> StartAsync(ILoginClient client, CancellationToken cancellationToken) =>
        Task.FromResult<AuthFlowResult>(new AuthFlowResult.Denied(LoginDeniedReason.BadAccount));
}
