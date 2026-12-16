using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Shared.Domain.Users;
using Shared.Domain;

namespace Shared.Auth;

public sealed class PlatformTokens : IDisposable
{
    private const string AccessIssuer = "IdentityService";
    private readonly RSA accessPublic;
    private readonly RSA? accessPrivate;
    private readonly RSA? monitoringPrivate;
    private readonly RSA? monitoringPublic;
    private readonly TimeProvider time;
    private readonly JwtSecurityTokenHandler handler = new() { MapInboundClaims = false };

    public PlatformTokens(IConfiguration configuration, TimeProvider time) {
        this.time = time;
        accessPublic = Load(configuration["Auth:PublicKeyPath"])
            ?? throw new InvalidOperationException("Set Auth__PublicKeyPath.");
        accessPrivate = Load(configuration["Auth:PrivateKeyPath"]);
        monitoringPrivate = Load(configuration["MonitoringAuth:PrivateKeyPath"]);
        monitoringPublic = Load(configuration["MonitoringAuth:PublicKeyPath"]);
    }

    public TokenValidationParameters AccessValidation => Validate(accessPublic, AccessIssuer, "TestingPlatform");

    public string IssueAccess(Guid userId, UserRole role, string? groupId) {
        List<Claim> claims = [new("sub", userId.ToString()), new("role", role.ToString())];
        if (groupId is not null) claims.Add(new("groupId", groupId));
        return Issue(accessPrivate, AccessIssuer, "TestingPlatform", claims, TimeSpan.FromHours(4));
    }

    public string IssueMonitoring(Guid attemptId, Guid sessionId, Guid studentId) =>
        Issue(monitoringPrivate, "TestTakingService", "MonitoringService",
            [new("attemptId", attemptId.ToString()), new("sessionId", sessionId.ToString()),
                new("studentId", studentId.ToString())], TimeSpan.FromMinutes(3));

    public MonitoringClaims? ReadMonitoring(string token) {
        if (monitoringPublic is null || token.Length > 8192) return null;
        try {
            var principal = handler.ValidateToken(token,
                Validate(monitoringPublic, "TestTakingService", "MonitoringService"), out _);
            return TryGuid(principal, "attemptId", out var attempt) && TryGuid(principal, "sessionId", out var session)
                && TryGuid(principal, "studentId", out var student) ? new(attempt, session, student) : null;
        }
        catch (Exception exception) when (exception is SecurityTokenException or ArgumentException) {
            return null;
        }
    }

    private static bool TryGuid(ClaimsPrincipal principal, string claim, out Guid id) =>
        Guid.TryParse(principal.FindFirstValue(claim), out id) && id != Guid.Empty;

    private string Issue(RSA? signer, string issuer, string audience, IEnumerable<Claim> claims, TimeSpan duration) {
        var now = time.GetUtcNow().UtcDateTime;
        var credentials = new SigningCredentials(new RsaSecurityKey(signer
            ?? throw new InvalidOperationException("Signing key is not configured.")), SecurityAlgorithms.RsaSha256);
        return handler.WriteToken(new JwtSecurityToken(issuer, audience, claims, now, now + duration, credentials));
    }

    private TokenValidationParameters Validate(RSA verifier, string issuer, string audience) => new() {
        IssuerSigningKey = new RsaSecurityKey(verifier),
        ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
        ValidateIssuerSigningKey = true,
        RequireSignedTokens = true,
        ValidIssuer = issuer,
        ValidateIssuer = true,
        ValidAudience = audience,
        ValidateAudience = true,
        ValidateLifetime = true,
        RequireExpirationTime = true,
        LifetimeValidator = (notBefore, expires, _, _) => {
            var now = time.GetUtcNow().UtcDateTime;
            return expires > now && notBefore <= now + TimeSpan.FromSeconds(5);
        },
        RoleClaimType = "role",
        NameClaimType = "sub"
    };

    private static RSA? Load(string? path) {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var key = RSA.Create();
        try {
            key.ImportFromPem(File.ReadAllText(path));
            if (key.KeySize < 2048) throw new InvalidOperationException("RSA key must be at least 2048 bits.");
            return key;
        }
        catch {
            key.Dispose();
            throw;
        }
    }

    public void Dispose() {
        accessPublic.Dispose();
        accessPrivate?.Dispose();
        monitoringPrivate?.Dispose();
        monitoringPublic?.Dispose();
    }
}