using System.Security.Cryptography;
using System.Text;
using AAEmu.Login.Utils;
using MySql.Data.MySqlClient;

namespace AAEmu.Login.Core.Authentication;

/// <summary>One transactional writer for verified signup; no active users exist before confirmation.</summary>
public sealed class MySqlRegistrationStore(IMySqlConnectionFactory connections) : IRegistrationStore
{
    public const string Schema = """
        CREATE TABLE IF NOT EXISTS asgard_registration_pending (
          id CHAR(64) CHARACTER SET ascii COLLATE ascii_bin PRIMARY KEY,
          username VARCHAR(32) NOT NULL, email VARCHAR(128) NOT NULL,
          password_hash TEXT NOT NULL, korea_hash VARCHAR(120) NOT NULL, code_hash CHAR(64) NOT NULL,
          address VARCHAR(64) NOT NULL, created_at BIGINT NOT NULL, expires_at BIGINT NOT NULL,
          attempts INT NOT NULL DEFAULT 0, sent BOOLEAN NOT NULL DEFAULT FALSE,
          INDEX(address,created_at), INDEX(email,created_at), INDEX(expires_at)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
        CREATE TABLE IF NOT EXISTS asgard_verified_accounts (
          account_id INT UNSIGNED PRIMARY KEY, verified_at BIGINT NOT NULL,
          email VARCHAR(128) NOT NULL
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
        """;
    public async Task Initialize(CancellationToken ct)
    {
        await using var db=connections.CreateConnection();await using var cmd=db.CreateCommand();cmd.CommandText=Schema;
        await cmd.ExecuteNonQueryAsync(ct);
    }
    private async Task<T> Locked<T>(Func<MySqlConnection,MySqlTransaction,Task<T>> action,CancellationToken ct)
    {
        await using var db=connections.CreateConnection();await using var cmd=db.CreateCommand();
        var key="asgard:signup:"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(db.Database.ToLowerInvariant())))[..16];
        cmd.CommandText="SELECT GET_LOCK(@key,5)";cmd.Parameters.AddWithValue("@key",key);
        if(Convert.ToInt32(await cmd.ExecuteScalarAsync(ct))!=1)throw new InvalidOperationException("Registration is busy");
        try
        {
            await using var transaction=await db.BeginTransactionAsync(ct);
            var result=await action(db,transaction);await transaction.CommitAsync(CancellationToken.None);return result;
        }
        finally{cmd.CommandText="SELECT RELEASE_LOCK(@key)";await cmd.ExecuteScalarAsync(CancellationToken.None);}
    }
    public Task<string?> Add(PendingRegistration p,CancellationToken ct)=>Locked<string?>(async(db,tx)=>
    {
        await using var cmd=db.CreateCommand();cmd.Transaction=tx;
        // Expired pending signup is not an account. Retain at most 24 h of request metadata.
        cmd.CommandText="DELETE FROM asgard_registration_pending WHERE expires_at<@old";cmd.Parameters.AddWithValue("@old",p.CreatedAt-86400);await cmd.ExecuteNonQueryAsync(ct);cmd.Parameters.Clear();
        cmd.CommandText="SELECT COUNT(*) FROM users WHERE LOWER(username)=LOWER(@user)";cmd.Parameters.AddWithValue("@user",p.Username);
        if(Convert.ToInt32(await cmd.ExecuteScalarAsync(ct))>0)return "This account name is already in use.";
        cmd.Parameters.Clear();cmd.CommandText="SELECT COUNT(*) FROM asgard_registration_pending WHERE created_at>@hour AND (address=@ip OR email=@email)";
        cmd.Parameters.AddWithValue("@hour",p.CreatedAt-3600);cmd.Parameters.AddWithValue("@ip",p.Address);cmd.Parameters.AddWithValue("@email",p.Email);
        if(Convert.ToInt32(await cmd.ExecuteScalarAsync(ct))>=3)return "Too many registration requests. Please try again in one hour.";
        cmd.Parameters.Clear();cmd.CommandText="""
            INSERT INTO asgard_registration_pending(id,username,email,password_hash,korea_hash,code_hash,address,created_at,expires_at)
            VALUES(@id,@user,@email,@password,@korea,@code,@ip,@created,@expires)
            """;
        cmd.Parameters.AddWithValue("@id",p.Id);cmd.Parameters.AddWithValue("@user",p.Username);cmd.Parameters.AddWithValue("@email",p.Email);
        cmd.Parameters.AddWithValue("@password",p.PasswordHash);cmd.Parameters.AddWithValue("@korea",p.KoreaHash);cmd.Parameters.AddWithValue("@code",p.CodeHash);
        cmd.Parameters.AddWithValue("@ip",p.Address);cmd.Parameters.AddWithValue("@created",p.CreatedAt);cmd.Parameters.AddWithValue("@expires",p.ExpiresAt);
        await cmd.ExecuteNonQueryAsync(ct);return null;
    },ct);
    public async Task Sent(string id,bool sent,CancellationToken ct)
    {
        await using var db=connections.CreateConnection();await using var cmd=db.CreateCommand();
        cmd.CommandText=sent?"UPDATE asgard_registration_pending SET sent=1 WHERE id=@id":"UPDATE asgard_registration_pending SET sent=0,password_hash='',korea_hash='',code_hash='' WHERE id=@id";
        cmd.Parameters.AddWithValue("@id",id);await cmd.ExecuteNonQueryAsync(ct);
    }
    public Task<string?> Confirm(string id,string codeHash,long now,CancellationToken ct)=>Locked<string?>(async(db,tx)=>
    {
        const string invalid="Verification code is invalid or expired. Start registration again if necessary.";
        await using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="SELECT * FROM asgard_registration_pending WHERE id=@id FOR UPDATE";cmd.Parameters.AddWithValue("@id",id);
        string user,email,password,korea,expected;long expires;int attempts;bool sent;
        await using(var reader=await cmd.ExecuteReaderAsync(ct))
        {
            if(!await reader.ReadAsync(ct))return invalid;
            user=reader.GetString(reader.GetOrdinal("username"));email=reader.GetString(reader.GetOrdinal("email"));password=reader.GetString(reader.GetOrdinal("password_hash"));
            korea=reader.GetString(reader.GetOrdinal("korea_hash"));expected=reader.GetString(reader.GetOrdinal("code_hash"));expires=reader.GetInt64(reader.GetOrdinal("expires_at"));
            attempts=reader.GetInt32(reader.GetOrdinal("attempts"));sent=reader.GetBoolean(reader.GetOrdinal("sent"));
        }
        if(!sent||expires<=now||attempts>=5)return invalid;
        if(!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected),Encoding.ASCII.GetBytes(codeHash)))
        {
            cmd.CommandText="UPDATE asgard_registration_pending SET attempts=attempts+1 WHERE id=@id";await cmd.ExecuteNonQueryAsync(ct);return invalid;
        }
        cmd.Parameters.Clear();cmd.CommandText="SELECT COUNT(*) FROM users WHERE LOWER(username)=LOWER(@user)";cmd.Parameters.AddWithValue("@user",user);
        if(Convert.ToInt32(await cmd.ExecuteScalarAsync(ct))>0)return "This account name is already in use.";
        cmd.CommandText="""
            INSERT INTO users(username,password,korea_challenge_hash,email,last_ip,last_login,created_at,updated_at)
            VALUES(@user,@password,@korea,@email,'',0,@now,@now)
            """;
        cmd.Parameters.AddWithValue("@password",password);cmd.Parameters.AddWithValue("@korea",korea);cmd.Parameters.AddWithValue("@email",email);cmd.Parameters.AddWithValue("@now",now);
        await cmd.ExecuteNonQueryAsync(ct);var account=cmd.LastInsertedId;
        cmd.Parameters.Clear();cmd.CommandText="INSERT INTO asgard_verified_accounts(account_id,verified_at,email) VALUES(@account,@now,@email)";
        cmd.Parameters.AddWithValue("@account",account);cmd.Parameters.AddWithValue("@now",now);cmd.Parameters.AddWithValue("@email",email);await cmd.ExecuteNonQueryAsync(ct);
        cmd.Parameters.Clear();cmd.CommandText="UPDATE asgard_registration_pending SET sent=0,password_hash='',korea_hash='',code_hash='' WHERE id=@id";cmd.Parameters.AddWithValue("@id",id);await cmd.ExecuteNonQueryAsync(ct);
        return null;
    },ct);
}
