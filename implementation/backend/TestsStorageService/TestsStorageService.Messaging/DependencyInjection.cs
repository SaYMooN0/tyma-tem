using Microsoft.Extensions.DependencyInjection;
using Shared.Infrastructure.Kafka;

namespace TestsStorageService.Messaging;

public static class DependencyInjection
{
    public static IServiceCollection AddMessaging(this IServiceCollection services) => services.AddEventHandler<ApplyTestPublication>();
}