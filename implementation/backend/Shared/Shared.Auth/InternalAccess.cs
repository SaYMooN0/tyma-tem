using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace Shared.Auth;

public static class InternalAccess
{
    public static bool HasInternalAccess(this HttpContext context, IConfiguration configuration) {
        var secret = configuration["Internal:ApiKey"];
        var supplied = context.Request.Headers["X-Internal-Key"].ToString();
        return !string.IsNullOrEmpty(secret) && supplied.Length <= 1024 &&
            CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied), Encoding.UTF8.GetBytes(secret));
    }
}