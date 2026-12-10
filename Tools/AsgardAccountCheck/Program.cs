using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AAEmu.Login.Core.Authentication;
using AAEmu.Login.Core.Controllers;
using AAEmu.Login.Core.Services;
using AAEmu.Login.Core.Services.TwoFactor;
using AAEmu.Login.Models;
using AAEmu.Login.Utils;
using Asgard.Companion;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySql.Data.MySqlClient;
using OtpNet;

// Credentials arrive only on stdin. All mutations stay in a newly generated scratch schema.
// The only real email goes to the configured sender's own mailbox.
internal static class Program
{
    private sealed record Input(string RootPassword,string SourceDatabase,RegistrationOptions Mail);
    private sealed class Factory(string value):IMySqlConnectionFactory
    {public MySqlConnection CreateConnection(){var c=new MySqlConnection(value);c.Open();return c;}}
    private sealed class Clock:TimeProvider
    {public DateTimeOffset Now=DateTimeOffset.UtcNow;public override DateTimeOffset GetUtcNow()=>Now;}
    private sealed class Capture(IRegistrationMailer actual):IRegistrationMailer
    {
        public readonly Dictionary<string,string> Codes=[];public bool RealNext=true,Fail;public int RealMessages;
        public async Task Send(string email,string username,string id,string code,string language,CancellationToken ct)
        {if(Fail)throw new SmtpException("Deliberate integration failure");Codes[id]=code;if(RealNext){RealNext=false;await actual.Send(email,username,id,code,language,ct);RealMessages++;}}
    }
    private static string _phase="input";
    private static void Require(bool value,string label){_phase=label;if(!value)throw new InvalidOperationException("Account integration check failed");}
    private static async Task<long> Count(MySqlConnection db,string sql)
    {await using var c=db.CreateCommand();c.CommandText=sql;return Convert.ToInt64(await c.ExecuteScalarAsync());}
    private static async Task Sql(MySqlConnection db,string sql)
    {await using var c=db.CreateCommand();c.CommandText=sql;await c.ExecuteNonQueryAsync();}
    private static string Proof(AsgardLauncherChallenges.Challenge challenge,string username,string password)
    {
        var key=new byte[32];Sha256Crypt.ComputeRaw(password,challenge.Salt,challenge.Rounds,key);
        var proof=Convert.ToBase64String(HMACSHA256.HashData(key,Encoding.UTF8.GetBytes("asgard-launch-v1\n"+username+"\n"+challenge.Nonce))).TrimEnd('=').Replace('+','-').Replace('/','_');
        return challenge.Nonce+"."+proof;
    }
    private static string Totp(string secret,Clock clock)=>new Totp(Base32Encoding.ToBytes(secret),totpSize:8).ComputeTotp(clock.Now.UtcDateTime);
    public static async Task<int> Main()
    {
        string? schema=null;var created=false;MySqlConnection? root=null;object? result=null;
        try
        {
            var input=JsonSerializer.Deserialize<Input>(await Console.In.ReadToEndAsync())!;
            Require(Regex.IsMatch(input.SourceDatabase,"^[a-zA-Z0-9_]+$"),"source-name");
            var builder=new MySqlConnectionStringBuilder{Server="127.0.0.1",Port=3306,UserID="root",Password=input.RootPassword,Database="",SslMode=MySqlSslMode.Preferred};
            root=new MySqlConnection(builder.ConnectionString);await root.OpenAsync();
            var original=await Count(root,$"SELECT COUNT(*) FROM `{input.SourceDatabase}`.users");
            var suffix=Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();schema="asgard_registration_test_"+suffix;
            await Sql(root,$"CREATE DATABASE `{schema}` CHARACTER SET utf8mb4");
            created=true;
            await Sql(root,$"CREATE TABLE `{schema}`.users LIKE `{input.SourceDatabase}`.users; CREATE TABLE `{schema}`.user_2fa LIKE `{input.SourceDatabase}`.user_2fa");
            builder.Database=schema;var factory=new Factory(builder.ConnectionString);await using var db=factory.CreateConnection();
            var store=new MySqlRegistrationStore(factory);await store.Initialize(default);
            var clock=new Clock();var passwords=new PasswordService(new PasswordHasher<string>());var korea=Options.Create(new KoreaAuthOptions{Enabled=true,Rounds=1000});
            var config=Options.Create(new AppConfiguration{SecretKey="isolated-check",GameServers=[],AutoAccount=true,Registration=input.Mail});
            config.Value.Registration.Enabled=true;
            var mail=new Capture(new SmtpRegistrationMailer(config));
            var registration=new AccountRegistration(store,mail,passwords,config,korea,NullLogger<AccountRegistration>.Instance,clock);
            var security=new AccountSecurity(factory,passwords,korea,clock);await security.Initialize(default);
            var controller=new LoginController(null!,passwords,config,korea,factory,NullLogger<LoginController>.Instance);
            Require(!(await controller.LoginTrusted("Unregistered",IPAddress.Loopback,default)).Success,"trusted-auto-signup-off");
            Require(!(await controller.Login("Unregistered",Password.FromPlaintext("never-create-this"),IPAddress.Loopback,default)).Success,"password-auto-signup-off");
            Require(await Count(db,"SELECT COUNT(*) FROM users")==0,"no-auto-created-users");
            var username="mailcheck_"+suffix;var initialPassword="Initial-"+Guid.NewGuid().ToString("N");
            var request=new CompanionRegistration(username,input.Mail.FromAddress,initialPassword);
            var start=await registration.Start(request,IPAddress.Loopback,default);
            Require(start.Success&&mail.RealMessages==1,"smtp-accepted");Require(await Count(db,"SELECT COUNT(*) FROM users")==0,"unverified-not-login-account");
            var code=mail.Codes[start.RegistrationId];var wrong=code=="00000000"?"11111111":"00000000";
            Require(!(await registration.Confirm(new(start.RegistrationId,wrong),default)).Success,"wrong-verification-code");
            Require((await registration.Confirm(new(start.RegistrationId,code),default)).Success,"verified-account-created");
            Require(!(await registration.Confirm(new(start.RegistrationId,code),default)).Success,"verification-single-use");
            Require(await Count(db,"SELECT COUNT(*) FROM users")==1&&await Count(db,"SELECT COUNT(*) FROM asgard_verified_accounts")==1,"exactly-one-verified-account");
            Require(!(await registration.Start(request,IPAddress.Loopback,default)).Success,"duplicate-account-name");
            var id=(uint)await Count(db,"SELECT id FROM users LIMIT 1");
            var beforeStamp=await security.Stamp(id,default);var changedPassword="Changed-"+Guid.NewGuid().ToString("N");
            Require(!(await security.Change(id,"password",new("wrong",changedPassword),default)).Result.Success,"current-password-required");
            Require((await security.Change(id,"password",new(initialPassword,changedPassword),default)).Result.Success,"password-changed");
            Require(!AccountSecurity.SameStamp(beforeStamp,await security.Stamp(id,default)),"password-revokes-stamp");
            Require((await controller.Login(username,Password.FromPlaintext(changedPassword),IPAddress.Loopback,default)).Success,"changed-password-authenticates");
            Require(!(await controller.Login(username,Password.FromPlaintext(initialPassword),IPAddress.Loopback,default)).Success,"old-password-rejected");
            var setup=await security.Change(id,"mfa-start",new(changedPassword),default);
            Require(setup.Result.Success&&setup.Result.SetupSecret.Length>0&&setup.Result.SetupUri.Contains("digits=8"),"mfa-enrollment");
            Require((await security.Status(id,default))?.MfaEnabled==false,"mfa-not-active-before-confirmation");
            Require(!(await security.Change(id,"mfa-enable",new(changedPassword,Code:"bad"),default)).Result.Success,"wrong-enrollment-code");
            var enabled=await security.Change(id,"mfa-enable",new(changedPassword,Code:Totp(setup.Result.SetupSecret,clock)),default);
            Require(enabled.Result.Success&&enabled.Result.RecoveryCodes.Length==10,"mfa-activated-with-recovery");
            var challenges=new AsgardLauncherChallenges(controller,new TwoFactorService(new TwoFactorRepository(factory)),clock,security);
            async Task<AccountId?> Login(string factor="")
            {var challenge=(await challenges.IssueAsync(username,IPAddress.Loopback,default))!;return await challenges.ConsumeAsync(username,Proof(challenge,username,changedPassword),IPAddress.Loopback,default,factor);}
            Require(await Login() is null,"mfa-cannot-be-skipped");clock.Now=clock.Now.AddSeconds(30);var otp=Totp(setup.Result.SetupSecret,clock);
            Require((await Login(otp))?.Value==id,"mfa-login");Require(await Login(otp) is null,"totp-replay-rejected");
            var recovery=enabled.Result.RecoveryCodes[0];Require((await Login(recovery))?.Value==id,"recovery-login");Require(await Login(recovery) is null,"recovery-single-use");
            Require((await security.Status(id,default))?.RecoveryCodesRemaining==9,"recovery-count");
            var stamp=(await security.Stamp(id,default))!;var ticket=(await challenges.IssueAsync(username,IPAddress.Loopback,default,stamp))!;
            Require((await challenges.ConsumeAsync(username,Proof(ticket,username,changedPassword),IPAddress.Loopback,default))?.Value==id,"mfa-game-ticket");
            var stale=(await challenges.IssueAsync(username,IPAddress.Loopback,default,stamp))!;
            clock.Now=clock.Now.AddSeconds(30);
            Require((await security.Change(id,"mfa-disable",new(changedPassword,Code:Totp(setup.Result.SetupSecret,clock)),default)).Result.Success,"mfa-disabled-by-owner");
            Require(await challenges.ConsumeAsync(username,Proof(stale,username,changedPassword),IPAddress.Loopback,default) is null,"mfa-change-revokes-pending-ticket");
            Require((await security.Status(id,default)) is {MfaEnabled:false,RecoveryCodesRemaining:0},"disabled-mfa-clears-recovery");
            var expiry=await registration.Start(new("ExpiryUser","expiry@example.invalid",initialPassword),IPAddress.Parse("127.0.0.2"),default);
            Require(expiry.Success,"expiry-fixture");clock.Now=clock.Now.AddMinutes(31);
            Require(!(await registration.Confirm(new(expiry.RegistrationId,mail.Codes[expiry.RegistrationId]),default)).Success,"expired-signup-denied");
            var limited=await registration.Start(new("AttemptUser","attempt@example.invalid",initialPassword),IPAddress.Parse("127.0.0.3"),default);Require(limited.Success,"attempt-fixture");
            var actual=mail.Codes[limited.RegistrationId];wrong=actual=="00000000"?"11111111":"00000000";
            for(var i=0;i<5;i++)Require(!(await registration.Confirm(new(limited.RegistrationId,wrong),default)).Success,"incorrect-attempt");
            Require(!(await registration.Confirm(new(limited.RegistrationId,actual),default)).Success,"five-attempt-lock");
            mail.Fail=true;var failed=await registration.Start(new("MailFailure","failure@example.invalid",initialPassword),IPAddress.Parse("127.0.0.4"),default);Require(!failed.Success,"failed-mail-denied");mail.Fail=false;
            for(var i=0;i<3;i++)Require((await registration.Start(new("QuotaUser"+i,"quota"+i+"@example.invalid",initialPassword),IPAddress.Parse("127.0.0.5"),default)).Success,"quota-fixture");
            Require(!(await registration.Start(new("QuotaUser4","quota4@example.invalid",initialPassword),IPAddress.Parse("127.0.0.5"),default)).Success,"persistent-hourly-limit");
            var a=await registration.Start(new("ConcurrentUser","race1@example.invalid",initialPassword),IPAddress.Parse("127.0.0.6"),default);
            var b=await registration.Start(new("concurrentuser","race2@example.invalid",initialPassword),IPAddress.Parse("127.0.0.7"),default);
            Require(a.Success&&b.Success,"concurrent-fixtures");
            var confirmations=await Task.WhenAll(registration.Confirm(new(a.RegistrationId,mail.Codes[a.RegistrationId]),default),registration.Confirm(new(b.RegistrationId,mail.Codes[b.RegistrationId]),default));
            Require(confirmations.Count(r=>r.Success)==1,"concurrent-name-race");
            Require(await Count(root,$"SELECT COUNT(*) FROM `{input.SourceDatabase}`.users")==original,"existing-accounts-preserved");
            result=new{passed=true,mailAccount=username,realMessages=mail.RealMessages,verificationExpiryAndAttemptLimit=true,hourlyQuota=true,concurrentNameSafety=true,
                autoSignupDisabled=true,passwordChangeAndOldPasswordRejection=true,mfaOptIn=true,totpReplayRejected=true,recoverySingleUse=true,gameTicketsRespectMfa=true,existingAccountsPreserved=true};
        }
        catch(Exception ex){Console.WriteLine(JsonSerializer.Serialize(new{passed=false,phase=_phase,errorType=ex.GetType().Name,sqlNumber=ex is MySqlException m?m.Number:0}));return 1;}
        finally
        {
            if(root is not null)
            {
                if(created&&schema is not null&&Regex.IsMatch(schema,"^asgard_registration_test_[a-f0-9]{12}$"))await Sql(root,$"DROP DATABASE `{schema}`");
                await root.DisposeAsync();
            }
        }
        Console.WriteLine(JsonSerializer.Serialize(new{result,isolatedSchemaRemoved=true}));return 0;
    }
}
