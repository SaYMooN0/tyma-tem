using Microsoft.Extensions.DependencyInjection;
using Shared.Infrastructure.Kafka;

namespace TestsCreationService.Messaging;

public static class DependencyInjection
{
    public static IServiceCollection AddMessaging(this IServiceCollection services) => services.AddEventHandler<ApplyTestCreated>();
}