using System.Text.Json;
using System.Text.RegularExpressions;

namespace Shared.Domain.Tests.Rules;

public static class QuestionScoring
{
    public static decimal? InitialScore(SubmittedQuestion question) {
        if (question.Answer is not { } answer || answer.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return 0m;

        if (question.GradingRule.Mode == GradingMode.Manual)
            return IsManualSubmission(question) ? null : 0m;

        if (question.GradingRule.Mode == GradingMode.Regex)
            return MatchesRegex(answer, question.GradingRule.Pattern) ? question.MaxScore : 0m;

        if (question.ExpectedAnswer is not { } expected)
            return 0m;

        return question.AnswerPresentation.Kind switch {
            QuestionType.SingleChoice => ReadId(answer, out var choice) &&
                ReadId(expected, out var key) && choice == key ? question.MaxScore : 0m,
            QuestionType.MultipleChoice => ScoreChoices(question, answer, expected),
            QuestionType.Matching or QuestionType.Classification =>
                EqualAssignments(answer, expected) ? question.MaxScore : 0m,
            QuestionType.Ordering => ReadIds(answer) is { } ordered &&
                ReadIds(expected) is { } order && ordered.SequenceEqual(order) ? question.MaxScore : 0m,
            _ => 0m
        };
    }

    public static bool IsManualSubmission(SubmittedQuestion question) =>
        question.GradingRule.Mode == GradingMode.Manual &&
        question.Answer is { ValueKind: JsonValueKind.String } answer &&
        !string.IsNullOrWhiteSpace(answer.GetString());

    private static decimal ScoreChoices(SubmittedQuestion question, JsonElement answer, JsonElement expected) {
        var selected = ReadIds(answer);
        var key = ReadIds(expected)?.ToHashSet();
        if (selected is null || key is null || key.Count == 0)
            return 0m;

        if (question.GradingRule.Mode != GradingMode.Proportional)
            return key.SetEquals(selected) ? question.MaxScore : 0m;

        var correct = selected.Count(key.Contains);
        var incorrect = selected.Count - correct;
        return question.MaxScore * Math.Max(0, correct - incorrect) / key.Count;
    }

    private static bool EqualAssignments(JsonElement answer, JsonElement expected) {
        var selected = ReadAssignments(answer);
        var key = ReadAssignments(expected);
        return selected is not null && key is not null && selected.Count == key.Count &&
            key.All(pair => selected.TryGetValue(pair.Key, out var choice) && choice == pair.Value);
    }

    private static Dictionary<Guid, Guid>? ReadAssignments(JsonElement element) {
        if (element.ValueKind != JsonValueKind.Object)
            return null;

        var choices = new Dictionary<Guid, Guid>();
        foreach (var pair in element.EnumerateObject()) {
            if (!Guid.TryParse(pair.Name, out var item) || item == Guid.Empty ||
                !ReadId(pair.Value, out var choice) || !choices.TryAdd(item, choice))
                return null;
        }
        return choices;
    }

    private static List<Guid>? ReadIds(JsonElement element) {
        if (element.ValueKind != JsonValueKind.Array)
            return null;

        var ids = new List<Guid>();
        var seen = new HashSet<Guid>();
        foreach (var item in element.EnumerateArray()) {
            if (!ReadId(item, out var id) || !seen.Add(id))
                return null;
            ids.Add(id);
        }
        return ids;
    }

    private static bool ReadId(JsonElement element, out Guid id) {
        id = Guid.Empty;
        return element.ValueKind == JsonValueKind.String && element.TryGetGuid(out id) && id != Guid.Empty;
    }

    private static bool MatchesRegex(JsonElement answer, string? pattern) {
        if (answer.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(pattern))
            return false;

        try {
            return AnswerRules.CompileRegex(pattern).IsMatch(answer.GetString()!);
        }
        catch (ArgumentException) {
            return false;
        }
        catch (RegexMatchTimeoutException) {
            return false;
        }
    }
}
