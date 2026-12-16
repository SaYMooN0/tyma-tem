using Microsoft.Extensions.DependencyInjection;
using ResultsService.Core;
using Shared.Infrastructure.Postgres;

namespace ResultsService.Database;

public static class DependencyInjection
{
    public static IServiceCollection AddDatabase(this IServiceCollection services) =>
        services.AddMigrations(typeof(DependencyInjection).Assembly)
            .AddSingleton<IResultsRepository, ResultsRepository>()
            .AddSingleton<IResultsProjection, ResultsProjection>();
}