using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Ipfs.Server;

public sealed class ManagedInstanceLifetime(IHostApplicationLifetime application, FileInfo receipt) : BackgroundService {
    public static void Register(IServiceCollection services) {
        if (Environment.GetEnvironmentVariable("CANDOITALL_IPFS_PROCESS_RECEIPT") is { Length: > 0 } path) {
            if (!Path.IsPathFullyQualified(path)) {
                throw new InvalidOperationException("The managed IPFS process receipt requires an absolute path.");
            }
            services.AddHostedService(provider => new ManagedInstanceLifetime(
                provider.GetRequiredService<IHostApplicationLifetime>(), new FileInfo(path)));
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        using var process = Process.GetCurrentProcess();
        var identity = new { processId = process.Id, startedUtc = process.StartTime.ToUniversalTime(), executablePath = Environment.ProcessPath };
        var temporary = receipt.FullName + "." + process.Id;
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(identity), stoppingToken);
        File.Move(temporary, receipt.FullName, overwrite: true);
        using var poll = new PeriodicTimer(TimeSpan.FromMilliseconds(300));
        do {
            if (File.Exists(receipt.FullName + ".stop")) {
                application.StopApplication();
                return;
            }
        } while (await poll.WaitForNextTickAsync(stoppingToken));
    }
}
