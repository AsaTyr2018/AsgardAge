using System.Net;
using System.Security.Cryptography;
using System.Text;
using AAEmu.Login.Core.Authentication;
using AAEmu.Login.Core.Controllers;
using AAEmu.Login.Core.PacketHandlers.C2L;
using AAEmu.Login.Core.Services;
using AAEmu.Login.Core.Services.TwoFactor;
using AAEmu.Login.Models;
using AAEmu.Login.Models.TwoFactor;

namespace AAEmu.UnitTests.Login;

public class AsgardLauncherChallengesTests
{
    private const string User = "ExamplePlayer";
    private static readonly IPAddress Ip = IPAddress.Parse("192.0.2.171");
    private readonly Mock<ILoginController> _accounts = Mock.Of<ILoginController>();
    private readonly Mock<ITwoFactorService> _twoFactor = Mock.Of<ITwoFactorService>();

    private AsgardLauncherChallenges Create(bool requireTwoFactor = false, bool banned = false, TimeProvider? clock = null)
    {
        var key = new byte[32];
        Sha256Crypt.ComputeRaw("test-password", "abc1234567890123", 1000, key);
        _accounts.GetKoreaAuthInfoAsync(Any<string>(), Any<CancellationToken>())
            .Returns(new KoreaAuthInfo(new AccountId(42), key, "abc1234567890123", 1000));
        _accounts.CheckBanStatusAsync(Any<AccountId>(), Any<CancellationToken>())
            .Returns((banned, LoginDeniedReason.BadAccount));
        _twoFactor.GetRequirementsAsync(Any<AccountId>(), Any<CancellationToken>())
            .Returns(new TwoFactorRequirements(requireTwoFactor, false, false));
        return new AsgardLauncherChallenges(_accounts.Object, _twoFactor.Object, clock);
    }

    private static string Token(AsgardLauncherChallenges.Challenge challenge, string password = "test-password")
    {
        var key = new byte[32];
        Sha256Crypt.ComputeRaw(password, challenge.Salt, challenge.Rounds, key);
        var proof = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes("asgard-launch-v1\n" + User + "\n" + challenge.Nonce));
        return challenge.Nonce + "." + Convert.ToBase64String(proof).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    [Test]
    public async Task ValidProofIsSingleUseAndBoundToTheAccount()
    {
        var store = Create();
        var challenge = (await store.IssueAsync(User, Ip, CancellationToken.None))!;
        var token = Token(challenge);
        var accepted = await store.ConsumeAsync(User, token, Ip, CancellationToken.None);
        var replay = await store.ConsumeAsync(User, token, Ip, CancellationToken.None);
        await Assert.That(accepted?.Value == 42).IsTrue();
        await Assert.That(replay is null).IsTrue();
    }

    [Test]
    public async Task WrongPasswordOrDifferentIpCannotAuthenticate()
    {
        var store = Create();
        var first = (await store.IssueAsync(User, Ip, CancellationToken.None))!;
        var second = (await store.IssueAsync(User, Ip, CancellationToken.None))!;
        var wrong = await store.ConsumeAsync(User, Token(first, "wrong-password"), Ip, CancellationToken.None);
        var otherIp = await store.ConsumeAsync(User, Token(second), IPAddress.Parse("192.0.2.172"), CancellationToken.None);
        await Assert.That(wrong is null).IsTrue();
        await Assert.That(otherIp is null).IsTrue();
    }

    [Test]
    public async Task TwoFactorAccountsAreNotBypassed()
    {
        var store = Create(requireTwoFactor: true);
        var challenge = (await store.IssueAsync(User, Ip, CancellationToken.None))!;
        var result = await store.ConsumeAsync(User, Token(challenge), Ip, CancellationToken.None);
        await Assert.That(result is null).IsTrue();
    }

    [Test]
    public async Task BannedAccountIsDeniedAfterProof()
    {
        var store = Create(banned: true);
        var challenge = (await store.IssueAsync(User, Ip, CancellationToken.None))!;
        var result = await store.ConsumeAsync(User, Token(challenge), Ip, CancellationToken.None);
        await Assert.That(result is null).IsTrue();
    }

    [Test]
    public async Task ExpiredChallengeCannotAuthenticate()
    {
        var clock = new TestClock();
        var store = Create(clock: clock);
        var challenge = (await store.IssueAsync(User, Ip, CancellationToken.None))!;
        clock.Now = clock.Now.AddMinutes(4);
        var result = await store.ConsumeAsync(User, Token(challenge), Ip, CancellationToken.None);
        await Assert.That(result is null).IsTrue();
    }
    [Test]
    public async Task GameTicketCannotBeIssuedFromAnUnvalidatedSecurityStamp()
    {
        await Assert.That(await Create(requireTwoFactor:true).IssueAsync(User,Ip,CancellationToken.None,new string('A',64))).IsNull();
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
