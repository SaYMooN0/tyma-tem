using Shared.WebApplication;
using TestsStorageService.Application;
using TestsStorageService.Database;
using TestsStorageService.Messaging;

var builder = WebApplication.CreateBuilder(args).AddPlatform("tests_storage", "TestsStorageService");
builder.Services.AddDatabase().AddMessaging();
builder.Services.AddHttpClient("sessions", http => {
    http.BaseAddress = new Uri(builder.Configuration["Services:Sessions"] ?? "http://sessions:8080");
    http.Timeout = TimeSpan.FromSeconds(6);
    http.DefaultRequestHeaders.Add("X-Internal-Key", builder.Configuration["Internal:ApiKey"]
        ?? throw new InvalidOperationException("Set Internal__ApiKey."));
});
var app = builder.Build();
await app.UsePlatform();
app.MapPublishedTests();
await app.RunAsync();