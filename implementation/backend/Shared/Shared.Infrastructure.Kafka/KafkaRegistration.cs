using Microsoft.Extensions.DependencyInjection;

namespace Shared.Infrastructure.Kafka;

public static class KafkaRegistration
{
    public static IServiceCollection AddEventHandler<T>(this IServiceCollection services) where T : class, IKafkaEventHandler
        => services.AddSingleton<IKafkaEventHandler, T>();

    public static IServiceCollection AddPlatformKafka(this IServiceCollection services, KafkaSettings settings) {
        services.AddSingleton(settings);
        services.AddHostedService<OutboxPublisher>();
        services.AddHostedService<KafkaConsumer>();
        return services;
    }
}