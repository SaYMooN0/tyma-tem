using IdentityService.Core;
using Microsoft.Extensions.DependencyInjection;
using Shared.Infrastructure.Postgres;

namespace IdentityService.Database;

public static class DependencyInjection
{
    public static IServiceCollection AddDatabase(this IServiceCollection services) =>
        services.AddMigrations(typeof(DependencyInjection).Assembly)
            .AddSingleton<IUserRepository, PostgresUserRepository>();
}