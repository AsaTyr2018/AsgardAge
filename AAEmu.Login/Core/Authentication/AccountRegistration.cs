using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using AAEmu.Login.Core.Services;
using AAEmu.Login.Models;
using Asgard.Companion;
using Microsoft.Extensions.Options;

namespace AAEmu.Login.Core.Authentication;

public sealed record PendingRegistration(string Id, string Username, string Email, string PasswordHash,
    string KoreaHash, string CodeHash, string Address, long CreatedAt, long ExpiresAt);
public interface IRegistrationStore
{
    Task<string?> Add(PendingRegistration pending, CancellationToken ct);
    Task Sent(string id, bool sent, CancellationToken ct);
    Task<string?> Confirm(string id, string codeHash, long now, CancellationToken ct);
}
public interface IRegistrationMailer
{
    Task Send(string email, string username, string id, string code, string language, CancellationToken ct);
}

public sealed class AccountRegistration(IRegistrationStore store, IRegistrationMailer mailer,
    IPasswordService passwords, IOptions<AppConfiguration> configuration, IOptions<KoreaAuthOptions> korea,
    ILogger<AccountRegistration> logger, TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    public static bool Valid(CompanionRegistration? request)
    {
        if(request is null || request.Username?.Length is not (>=3 and <=32) ||
           !request.Username.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_') ||
           request.Password?.Length is not (>=12 and <=128) || request.Password.Any(char.IsControl) ||
           request.Email?.Length is not (>=3 and <=128) || request.Email.Any(char.IsControl) ||
           request.Language is not ("en" or "de")) return false;
        return MailAddress.TryCreate(request.Email,out var mail) && mail.DisplayName.Length==0 && mail.Address==request.Email;
    }
    public static string CodeHash(string id,string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id+"\n"+code)));
    public async Task<CompanionRegistrationResult> Start(CompanionRegistration request,IPAddress ip,CancellationToken ct)
    {
        if(!configuration.Value.Registration.Enabled)return new(false,"Registration is currently unavailable.");
        if(!Valid(request))return new(false,"Use 3–32 letters, digits or underscores, a valid email and a 12–128 character password.");
        var id=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var code=RandomNumberGenerator.GetInt32(100_000_000).ToString("D8",CultureInfo.InvariantCulture);
        var now=_clock.GetUtcNow();var expires=now.AddMinutes(30);
        var pending=new PendingRegistration(id,request.Username,request.Email,
            passwords.HashForStorage(Password.FromPlaintext(request.Password)),
            KoreaChallengeCrypt.Compute(request.Password,rounds:korea.Value.Rounds),CodeHash(id,code),
            ip.MapToIPv6().ToString(),now.ToUnixTimeSeconds(),expires.ToUnixTimeSeconds());
        var error=await store.Add(pending,ct);
        if(error is not null)return new(false,error);
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(12));
            await mailer.Send(request.Email,request.Username,id,code,request.Language,timeout.Token);
            await store.Sent(id,true,CancellationToken.None);
            return new(true,"Check your email and enter the 8-digit verification code.",id,expires);
        }
        catch(Exception ex) when(ex is SmtpException or IOException or OperationCanceledException or InvalidOperationException)
        {
            await store.Sent(id,false,CancellationToken.None);
            logger.LogWarning("Registration email delivery failed ({FailureType})",ex.GetType().Name);
            return new(false,"Verification email could not be sent. Please try again later.");
        }
    }
    public async Task<CompanionRegistrationResult> Confirm(CompanionRegistrationConfirmation request,CancellationToken ct)
    {
        if(!configuration.Value.Registration.Enabled)return new(false,"Registration is currently unavailable.");
        if(request?.RegistrationId?.Length!=64||!request.RegistrationId.All(char.IsAsciiHexDigit)||
           request.Code?.Length!=8||!request.Code.All(char.IsAsciiDigit))return new(false,"Enter the 8-digit code from your verification email.");
        var error=await store.Confirm(request.RegistrationId,CodeHash(request.RegistrationId,request.Code),_clock.GetUtcNow().ToUnixTimeSeconds(),ct);
        return error is null ? new(true,"Email verified. Your account is ready. Sign in to play.") : new(false,error);
    }
}

public sealed class SmtpRegistrationMailer(IOptions<AppConfiguration> options) : IRegistrationMailer
{
    public async Task Send(string email,string username,string id,string code,string language,CancellationToken ct)
    {
        var o=options.Value.Registration;
        if(string.IsNullOrWhiteSpace(o.SmtpHost)||o.SmtpPort is <1 or >65535||
           string.IsNullOrEmpty(o.SmtpUsername)||string.IsNullOrEmpty(o.SmtpPassword)||
           !MailAddress.TryCreate(o.FromAddress,out _))throw new InvalidOperationException("Registration mail configuration is incomplete");
        using var client=new SmtpClient(o.SmtpHost,o.SmtpPort){EnableSsl=true,UseDefaultCredentials=false,
            Credentials=new NetworkCredential(o.SmtpUsername,o.SmtpPassword),Timeout=12000};
        using var message=new MailMessage{From=new MailAddress(o.FromAddress,o.FromName),
            Subject=language=="de"?"AsgardAge: E-Mail bestätigen":"AsgardAge: verify your email",BodyEncoding=Encoding.UTF8,SubjectEncoding=Encoding.UTF8,
            Body=language=="de"?$"Hallo {username},\n\ndein AsgardAge-Bestätigungscode: {code}\n\nGib ihn innerhalb von 30 Minuten im Companion ein. Erst dann wird dein Konto angelegt.\n\nFalls du kein Konto angefordert hast, ignoriere diese E-Mail. Gib den Code nicht weiter.":
                $"Hello {username},\n\nYour AsgardAge verification code: {code}\n\nEnter it in the Companion within 30 minutes. Your account is created only after verification.\n\nIf you did not request an account, ignore this email. Do not share the code."};
        message.To.Add(new MailAddress(email));message.Headers.Add("X-AsgardAge-Account",username);
        await client.SendMailAsync(message,ct);
    }
}
