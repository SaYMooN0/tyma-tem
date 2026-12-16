using GradingService.Core;
using Shared.Domain.Serialization;
using Shared.Domain.Tests.Rules;

namespace GradingService.Database;

internal sealed record CardRow(
    string Work,
    string? Monitoring
)
{
    public GradingCard ToCard() {
        var work = AppJson.Read<GradingWork>(Work);
        foreach (var question in work.Submission.Questions) ContentRules.RequireValid(question.ContentItems, true);
        return new(work, Monitoring is null ? null : AppJson.Read<MonitoringSummary>(Monitoring));
    }
}