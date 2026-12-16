using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace Shared.Infrastructure.Postgres;

public static class MigrationRegistration
{
    public static IServiceCollection AddMigrations(this IServiceCollection services, Assembly assembly) {
        foreach (var resource in assembly.GetManifestResourceNames().Where(name => name.EndsWith(".sql", StringComparison.Ordinal))) {
            using var stream = assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException($"Missing migration {resource}.");
            using var reader = new StreamReader(stream);
            services.AddSingleton(new Migration(resource, reader.ReadToEnd()));
        }
        return services;
    }
}