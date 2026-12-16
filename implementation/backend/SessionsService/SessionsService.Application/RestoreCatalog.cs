using SessionsService.Core;
using Shared.WebApplication.TestStorage;

namespace SessionsService.Application;

internal sealed class RestoreCatalog(ISessions sessions, TestStorageClient storage, ILogger<RestoreCatalog> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct) {
        // Old SessionScheduled records did not carry immutable catalog metadata.
        while (!ct.IsCancellationRequested) {
            try {
                var ids = await sessions.MissingCatalogEntries(ct);
                foreach (var id in ids) {
                    var test = await storage.GetSettings(id, ct);
                    if (test is not null) await sessions.FillCatalogEntry(id, test.Name, test.Settings.Navigation, ct);
                }
                return;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException) {
                logger.LogWarning("Catalog unavailable while updating previous sessions. Retrying in ten seconds.");
                await Task.Delay(TimeSpan.FromSeconds(10), ct);
            }
        }
    }
}