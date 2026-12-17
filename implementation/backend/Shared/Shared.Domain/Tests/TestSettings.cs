using System.Text.Json.Serialization;

namespace Shared.Domain.Tests;

public sealed record TestSettings(
    NavigationMode Navigation = NavigationMode.FreeNavigation,
    AnswerOrder QuestionOrder = AnswerOrder.Preserve,
    bool AllowAnswerEditing = true,
    int? AttemptDurationSeconds = 1200,
    ResultVisibility? ResultVisibility = null,
    CorrectAnswersVisibility? CorrectAnswersVisibility = null,
    bool BlockSuspiciousActions = false
)
{
    [JsonIgnore]
    public ResultVisibility EffectiveResultVisibility => ResultVisibility ?? new(ResultVisibilityMode.Visible);
    [JsonIgnore]
    public CorrectAnswersVisibility EffectiveCorrectAnswersVisibility =>
        CorrectAnswersVisibility ?? new(CorrectAnswersVisibilityMode.Never);
}