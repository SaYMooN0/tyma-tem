using Microsoft.Extensions.DependencyInjection;
using Shared.Infrastructure.Postgres;
using TestsCreationService.Core;

namespace TestsCreationService.Database;

public static class DependencyInjection
{
    public static IServiceCollection AddDatabase(this IServiceCollection services) => services
        .AddMigrations(typeof(DependencyInjection).Assembly)
        .AddSingleton<IAttachments, PostgresAttachments>()
        .AddSingleton<PostgresDrafts>()
        .AddSingleton<IDrafts>(provider => provider.GetRequiredService<PostgresDrafts>())
        .AddSingleton<IDraftPublicationProjection>(provider => provider.GetRequiredService<PostgresDrafts>());
}