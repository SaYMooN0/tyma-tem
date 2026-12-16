using System.Text.Json.Serialization.Metadata;
using System.Text.Json;
using HttpResults = Microsoft.AspNetCore.Http.Results;
using Microsoft.AspNetCore.Http;
using Shared.Domain.Serialization;

namespace Shared.WebApplication.Results;

public static class ApiSuccess
{
    public static IResult Ok<T>(T value) => HttpResults.Json(value, Response<T>.Options);

    public static IResult Items<T>(IEnumerable<T> items) => HttpResults.Ok(new { isOk = true, items });

    public static IResult Created<T>(string location, T value) => new CreatedResult<T>(location, value);

    private sealed record CreatedResult<T>(string Location, T Value) : IResult
    {
        public Task ExecuteAsync(HttpContext context) {
            context.Response.Headers.Location = Location;
            return HttpResults.Json(Value, Response<T>.Options, statusCode: 201).ExecuteAsync(context);
        }
    }

    // Only the root HTTP DTO gets the discriminator. Kafka, nested DTOs and jsonb use their original contracts.
    private static class Response<T>
    {
        public static readonly JsonSerializerOptions Options = new(AppJson.Options) {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver().WithAddedModifier(info => {
                if (info.Type != typeof(T)) return;
                var flag = info.CreateJsonPropertyInfo(typeof(bool), "isOk");
                flag.Get = static _ => true;
                info.Properties.Insert(0, flag);
            })
        };
    }
}