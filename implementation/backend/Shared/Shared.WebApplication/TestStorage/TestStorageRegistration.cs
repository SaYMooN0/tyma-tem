using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Shared.WebApplication.TestStorage;

public static class TestStorageRegistration
{
    public static IServiceCollection AddTestStorageClient(this IServiceCollection services) =>
        services.AddHttpClient<TestStorageClient>((provider, http) => {
            var configuration = provider.GetRequiredService<IConfiguration>();
            http.BaseAddress = new Uri(configuration["Services:TestsStorage"] ?? "http://tests-storage:8080");
            http.Timeout = TimeSpan.FromSeconds(12);
            http.DefaultRequestHeaders.Add("X-Internal-Key", configuration["Internal:ApiKey"]
                ?? throw new InvalidOperationException("Set Internal__ApiKey."));
        }).Services;
}