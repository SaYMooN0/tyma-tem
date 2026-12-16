using Minio;
using Shared.WebApplication.Attachments;
using Shared.WebApplication;
using TestsCreationService.Application;
using TestsCreationService.Database;
using TestsCreationService.Messaging;

var builder = WebApplication.CreateBuilder(args).AddPlatform("tests_creation", "TestsCreationService");
builder.Services.AddAttachmentStorage();
builder.Services.AddDatabase().AddMessaging();
var app = builder.Build();
await app.UsePlatform();
await app.Services.GetRequiredService<IMinioClient>().EnsureBucket(app.Lifetime.ApplicationStopping);
app.MapAttachments();
app.MapDrafts();
await app.RunAsync();