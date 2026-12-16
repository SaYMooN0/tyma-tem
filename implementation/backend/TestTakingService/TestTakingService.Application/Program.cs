using Shared.WebApplication.Attachments;
using Shared.WebApplication.TestStorage;
using Shared.WebApplication;
using TestTakingService.Application;
using TestTakingService.Database;
using TestTakingService.Messaging;

var builder = WebApplication.CreateBuilder(args).AddPlatform("test_taking", "TestTakingService");
builder.Services.AddTestStorageClient();
builder.Services.AddAttachmentStorage();
builder.Services.AddDatabase();
builder.Services.AddMessaging();
builder.Services.AddSingleton<RuntimeEventStream>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<RuntimeEventStream>());
var app = builder.Build();
await app.UsePlatform();
app.MapRuntime();
app.MapAttempts();
await app.RunAsync();