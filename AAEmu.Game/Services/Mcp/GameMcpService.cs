using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models;
using AAEmu.Game.Services.Companion;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.AspNetCore;

namespace AAEmu.Game.Services.Mcp;

/// <summary>Optional MCP endpoint hosted inside the game server process.</summary>
public sealed class GameMcpService(
    IOptions<AppConfiguration> options,
    IWorldManager worldManager,
    IAuctionManager auctionManager,
    ISaveManager saveManager) : IHostedService
{
    private WebApplication _app;
    private X509Certificate2 _certificate;
    private CompanionLoginGateway _companionLogin;
    private UpdateFileProxy _updates;
    private LauncherDownloadGate _downloads;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var config = options.Value.Mcp;
        if (config == null || !config.Enabled)
            return;

        if (!IPAddress.TryParse(config.Host, out var address) || config.Port == 0 || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
            throw new InvalidOperationException("MCP requires a valid IP address and port.");
        if (string.IsNullOrWhiteSpace(config.Token) || Encoding.UTF8.GetByteCount(config.Token) < 32)
            throw new InvalidOperationException("MCP requires a token of at least 32 UTF-8 bytes.");

        if (!IPAddress.IsLoopback(address) && string.IsNullOrWhiteSpace(config.CertificateThumbprint))
            throw new InvalidOperationException("A TLS certificate is required for LAN MCP access.");
        if (!string.IsNullOrWhiteSpace(config.CertificateThumbprint))
        {
            using var store = new X509Store(StoreName.My, StoreLocation.LocalMachine);
            store.Open(OpenFlags.ReadOnly);
            var matches = store.Certificates.Find(X509FindType.FindByThumbprint, config.CertificateThumbprint, false);
            _certificate = matches.Cast<X509Certificate2>().FirstOrDefault(c => c.HasPrivateKey && c.NotAfter > DateTime.Now)
                ?? throw new InvalidOperationException("MCP TLS certificate with private key was not found or is expired.");
        }

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(server => server.Limits.MaxRequestBodySize = 8192);
        CompanionApi.ConfigureServices(builder.Services);
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(server => server.Listen(address, config.Port, listener =>
        {
            if (_certificate is not null) listener.UseHttps(_certificate);
        }));
        builder.Services.AddSingleton(worldManager);
        builder.Services.AddSingleton(auctionManager);
        builder.Services.AddSingleton(saveManager);
        builder.Services.AddSingleton(new GmTravelService(worldManager));
        builder.Services.AddMcpServer().WithHttpTransport().WithTools<GameMcpTools>();

        _app = builder.Build();
        CompanionApi companion = null;
        if (options.Value.Companion.Enabled)
        {
            if (_certificate is null) throw new InvalidOperationException("Companion requires HTTPS");
            _companionLogin = new CompanionLoginGateway(options.Value.Companion.LoginBridgeUrl, options.Value.SecretKey);
            var catalogRoot=Path.Combine(AppContext.BaseDirectory,"Data","Companion");
            var itemCatalog=File.Exists(Path.Combine(catalogRoot,"items.json"))?new CompanionItemCatalog(catalogRoot):null;
            companion = new CompanionApi(_companionLogin,
                new CompanionData(worldManager, auctionManager, ItemManager.Instance, LocalizationManager.Instance, AccountManager.Instance,itemCatalog), options.Value,
                trading: new CompanionTrading(worldManager, auctionManager), atlas: new CompanionWorldData(worldManager),
                catalog:itemCatalog);
        }
        if (options.Value.UpdateHosting.Enabled)
        {
            if(!string.IsNullOrEmpty(options.Value.UpdateHosting.DownloadPinHash))_downloads=new LauncherDownloadGate(options.Value.UpdateHosting);
            _updates = new UpdateFileProxy(options.Value.UpdateHosting.Origin,downloads:_downloads);
        }
        _app.UseRouting();
        _app.UseRateLimiter();
        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(config.Token));
        _app.Use(async (context, next) =>
        {
            if(_downloads is not null&&context.Request.Path=="/downloads/launcher/"&&
               (HttpMethods.IsGet(context.Request.Method)||HttpMethods.IsHead(context.Request.Method)||HttpMethods.IsPost(context.Request.Method)))
            {await next();return;}
            // Browser-origin requests are unnecessary for MCP clients and are rejected.
            if (context.Request.Headers.ContainsKey("Origin"))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            // Reverse-proxy reachability probes need a public response without exposing tools or account data.
            if (context.Request.Path == "/" && (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)))
            {
                await next();
                return;
            }

            if (_updates is not null && context.Request.Path.StartsWithSegments("/updates") &&
                (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)))
            {
                await next();
                return;
            }

            if (context.Request.Path.StartsWithSegments("/companion"))
            {
                if (companion is null) { context.Response.StatusCode = 404;return; }
                try
                {
                    await companion.Authorize(context);
                    if (context.Response.StatusCode != 401) await next();
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                { context.Response.StatusCode = 503; }
                return;
            }

            var authorization = context.Request.Headers.Authorization.ToString();
            var prefix = "Bearer ";
            if (!authorization.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                !CryptographicOperations.FixedTimeEquals(expectedHash,
                    SHA256.HashData(Encoding.UTF8.GetBytes(authorization[prefix.Length..]))))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
            await next();
        });
        _app.MapMethods("/", [HttpMethods.Get, HttpMethods.Head], (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.Text("AsgardAge", "text/plain", Encoding.UTF8);
        });
        if (_updates is not null)
            _app.MapMethods("/updates/{**path}", [HttpMethods.Get, HttpMethods.Head], (HttpContext context, string path = "") => _updates.Serve(context, path));
        if(_downloads is not null)
            _app.MapMethods("/downloads/launcher/",[HttpMethods.Get,HttpMethods.Head,HttpMethods.Post],_downloads.Portal);
        _app.MapMcp("/mcp");
        companion?.Map(_app);
        await _app.StartAsync(cancellationToken);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_app != null)
        {
            await _app.StopAsync(cancellationToken);
            await _app.DisposeAsync();
        }
        _certificate?.Dispose();
        _companionLogin?.Dispose();
        _updates?.Dispose();
    }
}
