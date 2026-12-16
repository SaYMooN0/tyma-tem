using Shared.Domain.Tests;

namespace TestTakingService.Core;

public static class RuntimeRules
{
    public static bool ShowReference(CorrectAnswersVisibility visibility, DateTimeOffset now,
        DateTimeOffset? attemptFinished, bool sessionFinished, bool revealed) => revealed || visibility.Mode switch {
            CorrectAnswersVisibilityMode.AfterAttempt => attemptFinished is not null,
            CorrectAnswersVisibilityMode.AfterSession => sessionFinished,
            CorrectAnswersVisibilityMode.AfterDate => visibility.At <= now,
            _ => false
        };

    public static bool CanAnswer(NavigationMode mode, int question, int current, bool accepting, bool paused) => mode switch {
        NavigationMode.FreeNavigation => true,
        NavigationMode.OnlyForward => question == current,
        NavigationMode.SharedAndControlled => question == current && accepting && !paused,
        _ => false
    };
}