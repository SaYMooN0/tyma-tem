using Microsoft.Extensions.DependencyInjection;
using Shared.Infrastructure.Kafka;
using Shared.Infrastructure.Postgres;
using TestTakingService.Core;

namespace TestTakingService.Database;

public static class DependencyInjection
{
    public static IServiceCollection AddDatabase(this IServiceCollection services) => services
        .AddMigrations(typeof(PostgresRuntime).Assembly)
        .AddSingleton<PostgresRuntime>()
        .AddSingleton<IAttempts>(sp => sp.GetRequiredService<PostgresRuntime>())
        .AddSingleton<IRuntimeQueries>(sp => sp.GetRequiredService<PostgresRuntime>())
        .AddSingleton<IRuntimeCommands>(sp => sp.GetRequiredService<PostgresRuntime>())
        .AddSingleton<IRuntimePresence>(sp => sp.GetRequiredService<PostgresRuntime>())
        .AddSingleton<IRuntimeProjection>(sp => sp.GetRequiredService<PostgresRuntime>())
        .AddSingleton<IOutboxAcknowledgement, MarkAttemptSent>()
        .AddHostedService<RuntimeWorkers>();
}