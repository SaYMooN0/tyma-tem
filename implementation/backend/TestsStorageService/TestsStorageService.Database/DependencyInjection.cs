using Microsoft.Extensions.DependencyInjection;
using Shared.Infrastructure.Postgres;
using TestsStorageService.Core;

namespace TestsStorageService.Database;

public static class DependencyInjection
{
    public static IServiceCollection AddDatabase(this IServiceCollection services) => services
        .AddMigrations(typeof(DependencyInjection).Assembly)
        .AddSingleton<PostgresPublishedTests>()
        .AddSingleton<IPublishedTests>(provider => provider.GetRequiredService<PostgresPublishedTests>())
        .AddSingleton<ITestPublicationStore>(provider => provider.GetRequiredService<PostgresPublishedTests>());
}