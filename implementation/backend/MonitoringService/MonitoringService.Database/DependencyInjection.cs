using Microsoft.Extensions.DependencyInjection;
using MonitoringService.Core;
using Shared.Infrastructure.Postgres;

namespace MonitoringService.Database;

public static class DependencyInjection
{
    public static IServiceCollection AddDatabase(this IServiceCollection services) =>
        services.AddMigrations(typeof(DependencyInjection).Assembly)
            .AddSingleton<PostgresMonitoringRepository>()
            .AddSingleton<IMonitoringRepository>(provider => provider.GetRequiredService<PostgresMonitoringRepository>())
            .AddSingleton<IMonitoringProjection>(provider => provider.GetRequiredService<PostgresMonitoringRepository>())
            .AddHostedService<GatherMonitoringLogs>();
}