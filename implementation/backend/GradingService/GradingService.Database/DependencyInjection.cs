using GradingService.Core;
using Microsoft.Extensions.DependencyInjection;
using Shared.Infrastructure.Postgres;

namespace GradingService.Database;

public static class DependencyInjection
{
    public static IServiceCollection AddDatabase(this IServiceCollection services) =>
        services.AddMigrations(typeof(DependencyInjection).Assembly)
            .AddSingleton<GradingRepository>()
            .AddSingleton<IGradingRepository>(provider => provider.GetRequiredService<GradingRepository>())
            .AddSingleton<IGradingProjection>(provider => provider.GetRequiredService<GradingRepository>());
}