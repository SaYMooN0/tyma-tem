using GradingService.Application;
using GradingService.Database;
using GradingService.Messaging;
using Shared.WebApplication;

var builder = WebApplication.CreateBuilder(args);
builder.AddPlatform("grading", "grading-service");
builder.Services.AddDatabase();
builder.Services.AddMessaging();

var app = builder.Build();
await app.UsePlatform();
app.MapGradingRoutes();
await app.RunAsync();