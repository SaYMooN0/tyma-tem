using IdentityService.Application.Accounts;
using IdentityService.Application.Directory;
using IdentityService.Database;
using Shared.WebApplication;

var builder = WebApplication.CreateBuilder(args);
if (string.IsNullOrWhiteSpace(builder.Configuration["Auth:PrivateKeyPath"])) {
    throw new InvalidOperationException("Set Auth__PrivateKeyPath.");
}

builder.AddPlatform("identity", "identity-service");
builder.Services.AddDatabase();
builder.Services.AddAccounts();

var app = builder.Build();
await app.UsePlatform();
app.MapAccountEndpoints();
app.MapDirectoryEndpoints();
await app.RunAsync();