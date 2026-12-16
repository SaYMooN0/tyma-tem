using ResultsService.Application;
using ResultsService.Database;
using ResultsService.Messaging;
using Shared.WebApplication;

var builder = WebApplication.CreateBuilder(args);
builder.AddPlatform("results", "results-service");
builder.Services.AddDatabase();
builder.Services.AddMessaging();

var app = builder.Build();
await app.UsePlatform();
app.MapResultsRoutes();
await app.RunAsync();