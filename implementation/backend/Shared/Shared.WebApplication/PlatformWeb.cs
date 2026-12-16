using System.Text.Json.Serialization;
using System.Text.Json;
using AspNetApplication = Microsoft.AspNetCore.Builder.WebApplication;
using HttpResults = Microsoft.AspNetCore.Http.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shared.Auth;
using Shared.Infrastructure.Kafka;
using Shared.Infrastructure.Postgres;
using Shared.WebApplication.Results;

namespace Shared.WebApplication;

public static class PlatformWeb
{
    public static WebApplicationBuilder AddPlatform(this WebApplicationBuilder builder, string schema, string consumerGroup) {
        var config = builder.Configuration;
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(_ => new PlatformDatabase(
            config.GetConnectionString("Postgres") ?? throw new InvalidOperationException("Set ConnectionStrings__Postgres."),
            schema));
        builder.Services.AddPlatformKafka(new(
            config["Kafka:BootstrapServers"] ?? throw new InvalidOperationException("Set Kafka__BootstrapServers."),
            consumerGroup));
        builder.Services.ConfigureHttpJsonOptions(options => {
            options.SerializerOptions.AllowOutOfOrderMetadataProperties = true;
            options.SerializerOptions.AllowDuplicateProperties = false;
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        });
        builder.Services.AddPlatformAuth(ApiError.Result);
        return builder;
    }

    public static async Task UsePlatform(this AspNetApplication app) {
        await app.Services.GetRequiredService<PlatformDatabase>()
            .Migrate(app.Services.GetServices<Migration>(), app.Lifetime.ApplicationStopping);
        _ = app.Services.GetRequiredService<PlatformTokens>();
        app.UseExceptionHandler(branch => branch.Run(context => {
            var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
            var status = error is BadHttpRequestException badRequest ? badRequest.StatusCode :
                error is JsonException ? StatusCodes.Status400BadRequest : StatusCodes.Status500InternalServerError;
            if (status == StatusCodes.Status413PayloadTooLarge)
                return ApiError.Result(413, "payload_too_large", "Превышен размер запроса.").ExecuteAsync(context);
            return ApiError.Result(status, status < 500 ? "invalid_request" : "internal_error",
                status < 500 ? "Некорректный запрос." : "Внутренняя ошибка сервиса.").ExecuteAsync(context);
        }));
        app.UseStatusCodePages(context => {
            var http = context.HttpContext;
            var result = http.Response.StatusCode switch {
                StatusCodes.Status400BadRequest => ApiError.Result(400, "invalid_request", "Некорректный запрос."),
                StatusCodes.Status404NotFound => ApiError.Result(404, "route_not_found", "Маршрут не найден."),
                StatusCodes.Status413PayloadTooLarge => ApiError.Result(413, "payload_too_large", "Превышен размер запроса."),
                StatusCodes.Status503ServiceUnavailable => ApiError.Result(503, "unavailable", "Сервис недоступен."),
                var status => ApiError.Result(status, "request_failed", "Запрос не выполнен.")
            };
            return result.ExecuteAsync(http);
        });
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/health/ready", async (PlatformDatabase db, CancellationToken ct) =>
            await db.IsReady(ct) ? HttpResults.Ok(new { isOk = true, status = "ready" }) : HttpResults.StatusCode(503)).AllowAnonymous();
    }
}