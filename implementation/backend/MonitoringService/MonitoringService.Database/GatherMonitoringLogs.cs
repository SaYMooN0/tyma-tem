using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using MonitoringService.Core;
using Npgsql;

namespace MonitoringService.Database;

internal sealed class GatherMonitoringLogs(
    IMonitoringRepository repository, TimeProvider clock, ILogger<GatherMonitoringLogs> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct) {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), clock);
        while (await timer.WaitForNextTickAsync(ct)) {
            try {
                await repository.GatherDue(clock.GetUtcNow(), ct);
            }
            catch (NpgsqlException error) when (!ct.IsCancellationRequested) {
                logger.LogWarning("Monitoring log collection will retry after database error {ErrorType}.",
                    error.GetType().Name);
            }
        }
    }
}