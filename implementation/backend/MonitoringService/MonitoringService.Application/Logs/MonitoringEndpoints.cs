using Microsoft.AspNetCore.Mvc;

namespace MonitoringService.Application;

internal static class MonitoringEndpoints
{
    public static void MapMonitoringEndpoints(this WebApplication app) {
        app.MapPost("/attempts/{attemptId:guid}/presence", AcceptSignals.Sample).AllowAnonymous()
            .WithMetadata(new RequestSizeLimitAttribute(4096));
        var attempts = app.MapGroup("/attempts/{attemptId:guid}/monitoring-events");
        attempts.MapPost("", AcceptSignals.Handle).AllowAnonymous()
            .WithMetadata(new RequestSizeLimitAttribute(524_288));
        attempts.MapGet("", ReadLogs.GetAttempt).RequireAuthorization("Teacher");

        var sessions = app.MapGroup("/sessions/{sessionId:guid}/monitoring-events")
            .RequireAuthorization("Teacher");
        sessions.MapGet("", ReadLogs.GetSession);
    }

}