using Microsoft.Extensions.DependencyInjection;
using SessionsService.Core;
using Shared.Infrastructure.Postgres;

namespace SessionsService.Database;

public static class DependencyInjection
{
    public static IServiceCollection AddDatabase(this IServiceCollection services) => services
        .AddMigrations(typeof(DependencyInjection).Assembly)
        .AddSingleton<PostgresSessions>()
        .AddSingleton<ISessions>(provider => provider.GetRequiredService<PostgresSessions>())
        .AddSingleton<ISessionProjection>(provider => provider.GetRequiredService<PostgresSessions>())
        .AddHostedService<ScheduleClock>();
}