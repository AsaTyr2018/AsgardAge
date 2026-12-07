using System.Net;
using AAEmu.Login.Core.Authentication;
using AAEmu.Login.Core.Controllers;
using AAEmu.Login.Core.Network.Connections;
using AAEmu.Login.Core.PacketHandlers.C2L;

namespace AAEmu.UnitTests.Login;

public class TokenAuthFlowTests
{
    [Test]
    public async Task UnverifiedPassportIsDeniedWithoutLookingUpOrCreatingAnAccount()
    {
        var controller = Mock.Of<ILoginController>();
        var client = Mock.Of<ILoginClient>();
        var flow = new TokenAuthFlow(controller.Object, "ExamplePlayer", IPAddress.Loopback);

        var result = await flow.StartAsync(client.Object, CancellationToken.None);

        await Assert.That(result is AuthFlowResult.Denied { Reason: LoginDeniedReason.BadAccount }).IsTrue();
        Mock.VerifyNoOtherCalls(controller);
        Mock.VerifyNoOtherCalls(client);
    }
}
