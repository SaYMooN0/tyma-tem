using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TestTakingService.Database;

internal sealed class RuntimeWorkers(PostgresRuntime runtime, TimeProvider time, ILogger<RuntimeWorkers> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken ct) => Task.WhenAll(
        RunPeriodic(runtime.ProcessRuntimeClock, TimeSpan.FromMilliseconds(500), ct),
        RunPeriodic(runtime.PlanPool, TimeSpan.FromSeconds(1), ct),
        RunPeriodic(runtime.ExpirePresence, TimeSpan.FromSeconds(5), ct),
        RunPeriodic(runtime.PruneSentAttempts, TimeSpan.FromMinutes(1), ct),
        RunPeriodic(runtime.DeleteUnusedPools, TimeSpan.FromMinutes(1), ct),
        RunFiller(ct), RunFiller(ct), RunFiller(ct), RunFiller(ct));

    private async Task RunPeriodic(Func<CancellationToken, Task> action, TimeSpan interval, CancellationToken ct) {
        using var timer = new PeriodicTimer(interval, time);
        do {
            try { await action(ct); }
            catch (Exception ex) when (!ct.IsCancellationRequested) {
                logger.LogWarning("Runtime job {Method} will retry ({FailureType}).", action.Method.Name, ex.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(ct));
    }

    private async Task RunFiller(CancellationToken ct) {
        while (!ct.IsCancellationRequested) {
            try {
                if (await runtime.FillOneBatch(ct)) continue;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) {
                logger.LogWarning("Variant pool will retry ({FailureType}).", ex.GetType().Name);
            }
            await Task.Delay(TimeSpan.FromMilliseconds(250), time, ct);
        }
    }
}