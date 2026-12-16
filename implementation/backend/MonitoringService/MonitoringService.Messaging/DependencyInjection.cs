using Microsoft.Extensions.DependencyInjection;
using Shared.Infrastructure.Kafka;

namespace MonitoringService.Messaging;

public static class DependencyInjection
{
    public static IServiceCollection AddMessaging(this IServiceCollection services) {
        services.AddOptions<MonitoringOptions>().BindConfiguration("Monitoring")
            .Validate(options => options.BufferSeconds is >= 1 and <= 300,
                "Monitoring:BufferSeconds must be between 1 and 300.")
            .ValidateOnStart();

        return services.AddEventHandler<MonitoringEventHandler>();
    }
}