using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Shared.Domain.Errors;
using Shared.Domain.Users;
using Shared.Domain;

namespace Shared.Auth;

public static class AuthRegistration
{
    public static IServiceCollection AddPlatformAuth(this IServiceCollection services, Func<Err, IResult> errorResult) {
        services.AddSingleton<PlatformTokens>();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<PlatformTokens>((options, tokens) => {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = tokens.AccessValidation;
                options.Events = new JwtBearerEvents {
                    OnTokenValidated = context => {
                        if (context.Principal is not { } principal || principal.GetUserCtx() is UnauthenticatedUserCtx)
                            context.Fail("Invalid account claims.");
                        return Task.CompletedTask;
                    },
                    OnChallenge = context => {
                        context.HandleResponse();
                        context.Response.Headers.WWWAuthenticate = "Bearer";
                        return errorResult(new(ErrKind.Unauthenticated, "unauthenticated", "Требуется вход в систему."))
                            .ExecuteAsync(context.HttpContext);
                    },
                    OnForbidden = context => errorResult(new(ErrKind.Forbidden, "forbidden", "Недостаточно прав."))
                        .ExecuteAsync(context.HttpContext)
                };
            });
        services.AddAuthorizationBuilder()
            .AddPolicy("Teacher", p => p.RequireRole(nameof(UserRole.Teacher)))
            .AddPolicy("Student", p => p.RequireRole(nameof(UserRole.Student)));
        return services;
    }
}