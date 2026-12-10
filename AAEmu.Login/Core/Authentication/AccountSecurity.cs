using System.Security.Cryptography;
using System.Text;
using AAEmu.Login.Core.Services;
using AAEmu.Login.Models;
using AAEmu.Login.Utils;
using Asgard.Companion;
using Microsoft.Extensions.Options;
using MySql.Data.MySqlClient;
using OtpNet;

namespace AAEmu.Login.Core.Authentication;

/// <summary>Account-owned password/TOTP changes. Secrets are returned only during explicit enrollment.</summary>
public sealed class AccountSecurity(IMySqlConnectionFactory connections,IPasswordService passwords,
    IOptions<KoreaAuthOptions> korea,TimeProvider? clock=null)
{
    private readonly TimeProvider _clock=clock??TimeProvider.System;
    public const string Schema="""
        CREATE TABLE IF NOT EXISTS asgard_account_security (
          account_id INT UNSIGNED PRIMARY KEY, pending_secret VARCHAR(64) NOT NULL DEFAULT '',
          pending_expires BIGINT NOT NULL DEFAULT 0, last_otp_step BIGINT NOT NULL DEFAULT -1
        ) ENGINE=InnoDB;
        CREATE TABLE IF NOT EXISTS asgard_recovery_codes (
          account_id INT UNSIGNED NOT NULL, code_hash CHAR(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
          PRIMARY KEY(account_id,code_hash)
        ) ENGINE=InnoDB;
        """;
    public sealed record BridgeResult(CompanionSecurityResult Result,string Stamp);
    private sealed record Credentials(string User,string Password,string Korea,int Methods,string Secret,bool Verified,string Cert,string Phone,bool PhoneVerified,bool Banned)
    {
        public bool Otp=> (Methods&1)!=0&&Verified&&Secret.Length>0;
        public string Stamp=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n",new object[]{Password,Korea,Methods,Secret,Verified,Cert,Phone,PhoneVerified}))));
    }
    private static MySqlCommand Command(MySqlConnection db,MySqlTransaction? tx,string sql,params (string Name,object? Value)[] parameters)
    {
        var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText=sql;
        foreach(var (name,value) in parameters)cmd.Parameters.AddWithValue(name,value??DBNull.Value);return cmd;
    }
    private static async Task<int> Execute(MySqlConnection db,MySqlTransaction? tx,string sql,CancellationToken ct,params (string,object?)[] p)
    {await using var cmd=Command(db,tx,sql,p);return await cmd.ExecuteNonQueryAsync(ct);}
    private static async Task<long> Number(MySqlConnection db,MySqlTransaction? tx,string sql,CancellationToken ct,params (string,object?)[] p)
    {await using var cmd=Command(db,tx,sql,p);return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));}
    private static async Task<Credentials?> Read(MySqlConnection db,MySqlTransaction? tx,uint id,CancellationToken ct)
    {
        await using var cmd=Command(db,tx,"""
            SELECT u.username,u.password,u.korea_challenge_hash,u.banned,COALESCE(f.enabled_methods,0) methods,
              COALESCE(f.otp_secret,'') secret,COALESCE(f.otp_verified,0) verified,
              COALESCE(f.cert_pin_hash,'') cert,COALESCE(f.ars_phone_number,'') phone,COALESCE(f.ars_phone_verified,0) phone_verified
            FROM users u LEFT JOIN user_2fa f ON f.user_id=u.id WHERE u.id=@id
            """,("@id",id));
        await using var generic=await cmd.ExecuteReaderAsync(ct);var r=(MySqlDataReader)generic;
        return await r.ReadAsync(ct)?new(r.GetString("username"),r.GetString("password"),r.IsDBNull(r.GetOrdinal("korea_challenge_hash"))?"":r.GetString("korea_challenge_hash"),
            r.GetInt32("methods"),r.GetString("secret"),r.GetBoolean("verified"),r.GetString("cert"),r.GetString("phone"),r.GetBoolean("phone_verified"),r.GetBoolean("banned")):null;
    }
    public async Task Initialize(CancellationToken ct)
    {await using var db=connections.CreateConnection();await Execute(db,null,Schema,ct);}
    public async Task<string?> Stamp(uint id,CancellationToken ct)
    {await using var db=connections.CreateConnection();var c=await Read(db,null,id,ct);return c is {Banned:false}?c.Stamp:null;}
    public async Task<CompanionSecurityStatus?> Status(uint id,CancellationToken ct)
    {
        await using var db=connections.CreateConnection();var c=await Read(db,null,id,ct);if(c is null)return null;
        var count=await Number(db,null,"SELECT COUNT(*) FROM asgard_recovery_codes WHERE account_id=@id",ct,("@id",id));
        return new(c.Otp,(int)count);
    }
    public static bool SameStamp(string? expected,string? actual)=>expected?.Length==64&&actual?.Length==64&&
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected),Encoding.ASCII.GetBytes(actual));
    private async Task<T> Locked<T>(uint id,Func<MySqlConnection,MySqlTransaction,Task<T>> action,CancellationToken ct)
    {
        await using var db=connections.CreateConnection();var key="asgard:security:"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(db.Database.ToLowerInvariant())))[..16]+":"+id;
        if(await Number(db,null,"SELECT GET_LOCK(@key,5)",ct,("@key",key))!=1)throw new InvalidOperationException("Account security is busy");
        try{await using var tx=await db.BeginTransactionAsync(ct);var result=await action(db,tx);await tx.CommitAsync(CancellationToken.None);return result;}
        finally{await Number(db,null,"SELECT RELEASE_LOCK(@key)",CancellationToken.None,("@key",key));}
    }
    private bool PasswordCorrect(Credentials c,string password)=>password?.Length is >=1 and <=256&&
        passwords.VerifyPassword(c.Password,Password.FromPlaintext(password))!=PasswordVerificationResult.Failed;
    public static bool CheckTotp(string secret,string code,DateTimeOffset now,out long step)
    {
        step=-1;if(code?.Length!=8||!code.All(char.IsAsciiDigit))return false;
        try{return new Totp(Base32Encoding.ToBytes(secret),totpSize:8).VerifyTotp(now.UtcDateTime,code,out step,new VerificationWindow(1,1));}
        catch(ArgumentException){return false;}
    }
    private async Task<bool> Factor(MySqlConnection db,MySqlTransaction tx,uint id,Credentials c,string code,CancellationToken ct)
    {
        if(!c.Otp)return true;
        if(CheckTotp(c.Secret,code,_clock.GetUtcNow(),out var step))
        {
            await Execute(db,tx,"INSERT IGNORE INTO asgard_account_security(account_id) VALUES(@id)",ct,("@id",id));
            return await Execute(db,tx,"UPDATE asgard_account_security SET last_otp_step=@step WHERE account_id=@id AND last_otp_step<@step",ct,("@step",step),("@id",id))==1;
        }
        var normalized=(code??"").Replace("-","",StringComparison.Ordinal).ToUpperInvariant();
        if(normalized.Length!=24||!normalized.All(char.IsAsciiHexDigit))return false;
        var hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(normalized)));
        return await Execute(db,tx,"DELETE FROM asgard_recovery_codes WHERE account_id=@id AND code_hash=@hash",ct,("@id",id),("@hash",hash))==1;
    }
    public Task<bool> VerifyFactor(uint id,string code,CancellationToken ct)=>Locked(id,async(db,tx)=>
    {var c=await Read(db,tx,id,ct);return c is not null&&await Factor(db,tx,id,c,code,ct);},ct);
    private static async Task<string[]> Recovery(MySqlConnection db,MySqlTransaction tx,uint id,CancellationToken ct)
    {
        await Execute(db,tx,"DELETE FROM asgard_recovery_codes WHERE account_id=@id",ct,("@id",id));
        var codes=new string[10];
        for(var i=0;i<codes.Length;i++)
        {
            var raw=Convert.ToHexString(RandomNumberGenerator.GetBytes(12));codes[i]=raw[..8]+"-"+raw[8..16]+"-"+raw[16..];
            await Execute(db,tx,"INSERT INTO asgard_recovery_codes(account_id,code_hash) VALUES(@id,@hash)",ct,("@id",id),("@hash",Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(raw)))));
        }
        return codes;
    }
    public Task<BridgeResult> Change(uint id,string operation,CompanionSecurityRequest request,CancellationToken ct)=>Locked(id,async(db,tx)=>
    {
        BridgeResult Error(string message)=>new(new(false,message),"");
        var c=await Read(db,tx,id,ct);
        if(c is null||c.Banned||!PasswordCorrect(c,request.CurrentPassword))return Error("The current password is incorrect.");
        var now=_clock.GetUtcNow();var unix=now.ToUnixTimeSeconds();
        CompanionSecurityResult result;
        switch(operation)
        {
            case "password":
                if(request.NewPassword?.Length is not (>=12 and <=128)||request.NewPassword.Any(char.IsControl))return Error("Use a new password with 12–128 characters.");
                if(!await Factor(db,tx,id,c,request.Code,ct))return Error("Authenticator or recovery code is invalid or has already been used.");
                await Execute(db,tx,"UPDATE users SET password=@password,korea_challenge_hash=@korea,updated_at=@now WHERE id=@id",ct,
                    ("@password",passwords.HashForStorage(Password.FromPlaintext(request.NewPassword))),("@korea",KoreaChallengeCrypt.Compute(request.NewPassword,korea.Value.Rounds)),("@now",unix),("@id",id));
                result=new(true,"Password changed. Other Companion sessions and pending game tickets are invalidated.");break;
            case "mfa-start":
                if(c.Otp)return Error("MFA is already enabled.");
                var secret=Base32Encoding.ToString(RandomNumberGenerator.GetBytes(20));
                await Execute(db,tx,"INSERT INTO asgard_account_security(account_id,pending_secret,pending_expires) VALUES(@id,@secret,@expires) ON DUPLICATE KEY UPDATE pending_secret=@secret,pending_expires=@expires",ct,
                    ("@id",id),("@secret",secret),("@expires",now.AddMinutes(10).ToUnixTimeSeconds()));
                var uri="otpauth://totp/"+Uri.EscapeDataString("AsgardAge:"+c.User)+"?secret="+secret+"&issuer=AsgardAge&algorithm=SHA1&digits=8&period=30";
                result=new(true,"Add this key to your authenticator, then confirm an 8-digit code. MFA is not active yet.",secret,uri);break;
            case "mfa-enable":
                if(c.Otp)return Error("MFA is already enabled.");
                string pending;long expires;
                await using(var cmd=Command(db,tx,"SELECT pending_secret,pending_expires FROM asgard_account_security WHERE account_id=@id",("@id",id)))
                await using(var r=(MySqlDataReader)await cmd.ExecuteReaderAsync(ct))
                {if(!await r.ReadAsync(ct))return Error("MFA setup expired. Start again.");pending=r.GetString("pending_secret");expires=r.GetInt64("pending_expires");}
                if(expires<=unix||!CheckTotp(pending,request.Code,now,out var enabledStep))return Error("MFA setup code is invalid or expired.");
                await Execute(db,tx,"""
                    INSERT INTO user_2fa(user_id,enabled_methods,otp_secret,otp_verified,created_at,updated_at) VALUES(@id,1,@secret,1,@now,@now)
                    ON DUPLICATE KEY UPDATE enabled_methods=enabled_methods|1,otp_secret=@secret,otp_verified=1,updated_at=@now
                    """,ct,("@id",id),("@secret",pending),("@now",unix));
                await Execute(db,tx,"UPDATE asgard_account_security SET pending_secret='',pending_expires=0,last_otp_step=@step WHERE account_id=@id",ct,("@id",id),("@step",enabledStep));
                result=new(true,"MFA enabled. Save these recovery codes now; they are shown only once.",RecoveryCodes:await Recovery(db,tx,id,ct));break;
            case "mfa-disable":
            case "mfa-recovery":
                if(!c.Otp)return Error("MFA is not enabled.");
                if(!await Factor(db,tx,id,c,request.Code,ct))return Error("Authenticator or recovery code is invalid or has already been used.");
                if(operation=="mfa-recovery")result=new(true,"New recovery codes created. Previous recovery codes are invalid.",RecoveryCodes:await Recovery(db,tx,id,ct));
                else
                {
                    await Execute(db,tx,"UPDATE user_2fa SET enabled_methods=enabled_methods&254,otp_secret=NULL,otp_verified=0,updated_at=@now WHERE user_id=@id",ct,("@now",unix),("@id",id));
                    await Execute(db,tx,"DELETE FROM asgard_recovery_codes WHERE account_id=@id",ct,("@id",id));
                    await Execute(db,tx,"UPDATE asgard_account_security SET pending_secret='',pending_expires=0 WHERE account_id=@id",ct,("@id",id));
                    result=new(true,"MFA disabled for this account.");
                }
                break;
            default:return Error("Unsupported security operation.");
        }
        return new BridgeResult(result,(await Read(db,tx,id,ct))!.Stamp);
    },ct);
}
