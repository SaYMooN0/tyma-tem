using System.Text.Json;
using System.Text.RegularExpressions;

namespace Shared.Domain.Tests.Rules;

public static class AnswerRules
{
    public static bool IsValid(VariantAnswerPresentation presentation, JsonElement answer, bool complete = false) {
        var choices = presentation.Choices.Select(choice => choice.Id).ToHashSet();
        return presentation.Kind switch {
            QuestionType.SingleChoice => ReadId(answer, out var id) && choices.Contains(id),
            QuestionType.MultipleChoice => ValidList(answer, choices, complete ? 1 : 0),
            QuestionType.Ordering => ValidList(answer, choices, choices.Count),
            QuestionType.Matching => ValidMap(answer, presentation.Items, presentation.Choices, true, complete),
            QuestionType.Classification => ValidMap(answer, presentation.Items, presentation.Categories, false, complete),
            QuestionType.FreeInput => answer.ValueKind == JsonValueKind.String &&
                answer.GetString() is { Length: > 0 and <= 4000 } text && !string.IsNullOrWhiteSpace(text) && !text.Contains('\0'),
            _ => false
        };
    }

    private static bool ValidList(JsonElement answer, HashSet<Guid> choices, int minimum) {
        if (answer.ValueKind != JsonValueKind.Array || answer.GetArrayLength() < minimum
            || answer.GetArrayLength() > choices.Count) return false;
        var seen = new HashSet<Guid>();
        return answer.EnumerateArray().All(item => ReadId(item, out var id) && choices.Contains(id) && seen.Add(id));
    }

    private static bool ValidMap(JsonElement answer, Choice[] items, Choice[] categories, bool unique, bool complete) {
        if (answer.ValueKind != JsonValueKind.Object) return false;
        var allowed = categories.Select(category => category.Id).ToHashSet();
        var pending = items.Select(item => item.Id).ToHashSet();
        var used = new HashSet<Guid>();
        foreach (var pair in answer.EnumerateObject()) {
            if (!Guid.TryParse(pair.Name, out var item) || !pending.Remove(item) ||
                !ReadId(pair.Value, out var category) || !allowed.Contains(category) || (unique && !used.Add(category)))
                return false;
        }
        return !complete || pending.Count == 0;
    }

    private static bool ReadId(JsonElement answer, out Guid id) {
        id = default;
        return answer.ValueKind == JsonValueKind.String && answer.TryGetGuid(out id);
    }

    public static Regex CompileRegex(string pattern) {
        if (string.IsNullOrWhiteSpace(pattern) || pattern.Length > 500)
            throw new ArgumentException("Expected a regular expression of up to 500 characters.", nameof(pattern));

        var options = RegexOptions.CultureInvariant;
        if (pattern.StartsWith('/')) {
            var end = pattern.LastIndexOf('/');
            if (end > 0) {
                var flags = pattern[(end + 1)..];
                if (flags.Distinct().Count() != flags.Length || flags.Any(flag => !"imsu".Contains(flag)))
                    throw new ArgumentException("Invalid regular expression flags.", nameof(pattern));
                pattern = pattern[1..end];
                if (flags.Contains('i')) options |= RegexOptions.IgnoreCase;
                if (flags.Contains('m')) options |= RegexOptions.Multiline;
                if (flags.Contains('s')) options |= RegexOptions.Singleline;
            }
        }
        return new Regex(pattern, options, TimeSpan.FromMilliseconds(100));
    }

    public static QuestionGradingRule EffectiveRule(Question question) => question.GradingRule ??
        new(question.Kind switch {
            QuestionType.MultipleChoice => GradingMode.FullOrZero,
            QuestionType.FreeInput => GradingMode.Manual,
            _ => GradingMode.Exact
        });

    public static VariantAnswerPresentation Presentation(Question question) =>
        new(question.Kind, question.Choices ?? [], question.Items ?? [], question.Categories ?? []);
}