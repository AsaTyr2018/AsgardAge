using System.Text.Json;

namespace AsgardLauncher;

internal sealed record ServerProfile(string CompanionUrl, string? RootCertificate = null, string? CredentialScope = null, string? UpdateUrl = null)
{
    public static ServerProfile Current { get; } = Load();
    public Uri Endpoint => new(CompanionUrl,UriKind.Absolute);
    public Uri Updates => new(UpdateUrl ?? new Uri(Endpoint,"/updates/").AbsoluteUri,UriKind.Absolute);
    private static ServerProfile Load()
    {
        var configured=Environment.GetEnvironmentVariable("ASGARD_SERVER_PROFILE");
        var path=configured ?? Path.Combine(AppContext.BaseDirectory,"server.local.json");
        if(configured is null&&!File.Exists(path))path=Path.Combine(AppContext.BaseDirectory,"server.default.json");
        if(!File.Exists(path))return new("https://game.example.invalid:1281/companion/");
        var profile=JsonSerializer.Deserialize<ServerProfile>(File.ReadAllText(path)) ?? throw new InvalidDataException("Invalid server profile");
        if(!Uri.TryCreate(profile.CompanionUrl,UriKind.Absolute,out var url) || url.Scheme!="https" || url.UserInfo.Length!=0 || !url.AbsolutePath.EndsWith('/'))
            throw new InvalidDataException("Server profile requires an HTTPS companion URL ending in '/'.");
        return profile;
    }
}
