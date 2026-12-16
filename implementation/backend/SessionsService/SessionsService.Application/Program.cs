using SessionsService.Application;
using SessionsService.Database;
using SessionsService.Messaging;
using Shared.WebApplication.TestStorage;
using Shared.WebApplication;

var builder = WebApplication.CreateBuilder(args).AddPlatform("sessions", "SessionsService");
builder.Services.AddTestStorageClient();
builder.Services.AddHttpClient<ParticipantDirectory>(client => {
    client.BaseAddress = new Uri(builder.Configuration["Services:Identity"] ?? "http://identity-service:8080");
    client.Timeout = TimeSpan.FromSeconds(8);
    client.DefaultRequestHeaders.Add("X-Internal-Key", builder.Configuration["Internal:ApiKey"]
        ?? throw new InvalidOperationException("Set Internal__ApiKey."));
});
builder.Services.AddHostedService<RestoreCatalog>();
builder.Services.AddDatabase().AddMessaging();
var app = builder.Build();
await app.UsePlatform();
app.MapSessions();
await app.RunAsync();