using System.Data.Common;
using MonitoringService.Core;
using Shared.Infrastructure.Postgres;

namespace MonitoringService.Database;

internal sealed partial class PostgresMonitoringRepository(PlatformDatabase database, TimeProvider clock)
    : IMonitoringRepository, IMonitoringProjection
{
    private static DbConnection ConnectionOf(DbTransaction transaction) =>
        transaction.Connection ?? throw new InvalidOperationException("The monitoring transaction is closed.");
}