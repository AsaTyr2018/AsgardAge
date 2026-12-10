using System.Net;
using System.Net.Mail;
using AAEmu.Login.Core.Authentication;
using AAEmu.Login.Core.Services;
using AAEmu.Login.Models;
using Asgard.Companion;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AAEmu.UnitTests.Login;

public sealed class AccountRegistrationTests
{
    private static readonly CompanionRegistration Request=new("NewPlayer","player@example.invalid","a-long-test-password","en");
    private sealed class Store : IRegistrationStore
    {
        public PendingRegistration? Pending;public bool Ready;public int Confirms;
        public string? ConfirmHash;
        public Task<string?> Add(PendingRegistration p,CancellationToken ct){Pending=p;return Task.FromResult<string?>(null);}
        public Task Sent(string id,bool sent,CancellationToken ct){Ready=sent;return Task.CompletedTask;}
        public Task<string?> Confirm(string id,string codeHash,long now,CancellationToken ct){Confirms++;ConfirmHash=codeHash;return Task.FromResult<string?>(null);}
    }
    private sealed class Mailer : IRegistrationMailer
    {
        public string Code="";public int Calls;public bool Fail;public Task? Delivery;
        public async Task Send(string email,string username,string id,string code,string language,CancellationToken ct)
        {Code=code;Calls++;if(Fail)throw new SmtpException("Diagnostic delivery failure");if(Delivery is not null)await Delivery;}
    }
    private sealed class Clock : TimeProvider
    {public override DateTimeOffset GetUtcNow()=>new(2026,1,1,12,0,0,TimeSpan.Zero);}
    private static PasswordService Passwords()=>new(new PasswordHasher<string>());
    private static AccountRegistration Service(Store store,Mailer mailer,bool enabled=true)=>new(store,mailer,Passwords(),
        Options.Create(new AppConfiguration{SecretKey="test-only",GameServers=[],Registration=new(){Enabled=enabled}}),
        Options.Create(new KoreaAuthOptions{Rounds=1000}),NullLogger<AccountRegistration>.Instance,new Clock());
    [Test]
    public async Task RejectsHeaderInjectionInvalidNamesAndWeakPasswords()
    {
        await Assert.That(AccountRegistration.Valid(Request)).IsTrue();
        foreach(var request in new[]{Request with{Username="Name\r\nInjected"},Request with{Email="a@example.invalid\r\nBcc:b@example.invalid"},
                    Request with{Email="Someone <a@example.invalid>"},Request with{Password="short"},Request with{Language="cn"}})
            await Assert.That(AccountRegistration.Valid(request)).IsFalse();
    }
    [Test]
    public async Task DisabledRegistrationNeverWritesOrSends()
    {
        var store=new Store();var mail=new Mailer();
        await Assert.That((await Service(store,mail,false).Start(Request,IPAddress.Loopback,default)).Success).IsFalse();
        await Assert.That(store.Pending).IsNull();await Assert.That(mail.Calls).IsEqualTo(0);
    }
    [Test]
    public async Task PendingHashesAreCompatibleAndOnlyReadyAfterDelivery()
    {
        var store=new Store();var delivery=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var mail=new Mailer{Delivery=delivery.Task};var pending=Service(store,mail).Start(Request,IPAddress.Loopback,default);
        await Assert.That(store.Ready).IsFalse();delivery.SetResult();var result=await pending;
        await Assert.That(result.Success).IsTrue();await Assert.That(store.Ready).IsTrue();
        await Assert.That(result.RegistrationId.Length).IsEqualTo(64);
        await Assert.That(result.ExpiresAt).IsEqualTo(new Clock().GetUtcNow().AddMinutes(30));
        await Assert.That(store.Pending!.PasswordHash.Contains(Request.Password)).IsFalse();
        await Assert.That(Passwords().VerifyPassword(store.Pending.PasswordHash,Password.FromPlaintext(Request.Password))!=AAEmu.Login.Core.Services.PasswordVerificationResult.Failed).IsTrue();
        await Assert.That(KoreaChallengeCrypt.Verify(store.Pending.KoreaHash,Request.Password)).IsTrue();
        await Assert.That(store.Pending.CodeHash).IsEqualTo(AccountRegistration.CodeHash(result.RegistrationId,mail.Code));
        await Assert.That(result.Message.Contains(mail.Code)).IsFalse();
    }
    [Test]
    public async Task FailedMailDoesNotActivatePendingSignupOrExposeTheCode()
    {
        var store=new Store();var mail=new Mailer{Fail=true};
        var result=await Service(store,mail).Start(Request,IPAddress.Loopback,default);
        await Assert.That(result.Success).IsFalse();await Assert.That(store.Ready).IsFalse();
        await Assert.That(result.RegistrationId).IsEqualTo("");await Assert.That(result.Message.Contains(mail.Code)).IsFalse();
    }
    [Test]
    public async Task ConfirmationIsBoundToItsOpaqueRequestAndRejectsMalformedCodes()
    {
        var store=new Store();var service=Service(store,new Mailer());
        await Assert.That((await service.Confirm(new("bad","12345678"),default)).Success).IsFalse();
        await Assert.That(store.Confirms).IsEqualTo(0);
        var id=new string('A',64);await service.Confirm(new(id,"12345678"),default);
        await Assert.That(store.ConfirmHash).IsEqualTo(AccountRegistration.CodeHash(id,"12345678"));
        await Assert.That(store.ConfirmHash==AccountRegistration.CodeHash(new string('B',64),"12345678")).IsFalse();
    }
    [Test]
    public async Task AuthenticatorUsesEightDigitRfc6238CodesAndRejectsMalformedInput()
    {
        const string secret="GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";
        var now=DateTimeOffset.FromUnixTimeSeconds(59);
        await Assert.That(AccountSecurity.CheckTotp(secret,"94287082",now,out var step)).IsTrue();
        await Assert.That(step).IsEqualTo(1L);
        await Assert.That(AccountSecurity.CheckTotp(secret,"287082",now,out _)).IsFalse();
        await Assert.That(AccountSecurity.CheckTotp(secret,"94287082",now.AddMinutes(10),out _)).IsFalse();
        await Assert.That(AccountSecurity.SameStamp(new string('A',64),new string('A',64))).IsTrue();
        await Assert.That(AccountSecurity.SameStamp(new string('A',64),new string('B',64))).IsFalse();
        await Assert.That(AccountSecurity.SameStamp("","")).IsFalse();
    }
}
