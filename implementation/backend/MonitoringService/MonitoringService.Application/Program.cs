using MonitoringService.Application;
using MonitoringService.Database;
using MonitoringService.Messaging;
using Shared.WebApplication;

var builder = WebApplication.CreateBuilder(args);
if (string.IsNullOrWhiteSpace(builder.Configuration["MonitoringAuth:PublicKeyPath"])) {
    throw new InvalidOperationException("Set MonitoringAuth__PublicKeyPath.");
}

builder.AddPlatform("monitoring", "monitoring");
builder.Services.AddHttpClient<AttemptAccess>(client => {
    client.BaseAddress = new Uri(builder.Configuration["Services:TestTaking"] ?? "http://test-taking:8080");
    client.Timeout = TimeSpan.FromSeconds(4);
    client.DefaultRequestHeaders.Add("X-Internal-Key", builder.Configuration["Internal:ApiKey"]
        ?? throw new InvalidOperationException("Set Internal__ApiKey."));
});
builder.Services.AddDatabase();
builder.Services.AddMessaging();

var app = builder.Build();
await app.UsePlatform();
app.MapMonitoringEndpoints();
await app.RunAsync();