using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models;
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
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(server => server.Listen(address, config.Port, listener =>
        {
            if (_certificate is not null) listener.UseHttps(_certificate);
        }));
        builder.Services.AddSingleton(worldManager);
        builder.Services.AddSingleton(auctionManager);
        builder.Services.AddSingleton(saveManager);
        builder.Services.AddMcpServer().WithHttpTransport().WithTools<GameMcpTools>();

        _app = builder.Build();
        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(config.Token));
        _app.Use(async (context, next) =>
        {
            // Browser-origin requests are unnecessary for MCP clients and are rejected.
            if (context.Request.Headers.ContainsKey("Origin"))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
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
        _app.MapMcp("/mcp");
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
    }
}
