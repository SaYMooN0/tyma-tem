using System.Text.Json;
using Shared.Domain.Errors;
using Shared.Domain.Serialization;

namespace Shared.Domain.Tests.Rules;

public static class PublicationRules
{
    // Reserve room in an 8 MiB Kafka record for the issued presentation and up to 100 submitted text answers.
    public const int MaxSnapshotBytes = 2 * 1024 * 1024;

    public static TestContent Normalize(TestContent test) => test.Settings is { Navigation: NavigationMode.SharedAndControlled, AttemptDurationSeconds: not null } settings
        ? test with { Settings = settings with { AttemptDurationSeconds = null } }
        : test;

    public static TestContent ReadStored(string json, bool published) {
        var test = Normalize(AppJson.Read<TestContent>(json));
        foreach (var question in test.Questions ?? []) ContentRules.RequireValid(question?.ContentItems, published);
        return test;
    }

    public static ErrOrNothing Check(TestContent test) {
        var issues = Validate(test);
        if (issues.Count == 0) return new Ok();
        return new Err(ErrKind.Validation, "invalid_publication", "Проверьте содержимое теста.", issues
            .GroupBy(issue => issue.Path)
            .ToDictionary(group => group.Key, group => group.Select(issue => issue.Message).ToArray()));
    }

    public static IReadOnlyList<PublicationIssue> Validate(TestContent test) {
        List<PublicationIssue> issues = [];
        ContentRules.ValidateCover(test, issues);
        if (string.IsNullOrWhiteSpace(test.Name) || test.Name.Length > 200)
            issues.Add(new("name", "Укажите название от 1 до 200 символов."));

        var scores = new Dictionary<Guid, decimal>();
        var questions = test.Questions ?? [];
        if (questions.Length is < 1 or > 100)
            issues.Add(new("questions", "Добавьте от 1 до 100 вопросов."));
        for (var index = 0; index < Math.Min(questions.Length, 100); index++) {
            var question = questions[index];
            if (question is null) {
                issues.Add(new($"questions[{index}]", "Заполните вопрос."));
                continue;
            }

            var path = $"questions[{index}]";
            if (question.QuestionId == Guid.Empty || !scores.TryAdd(question.QuestionId, question.MaxPoints))
                issues.Add(new($"{path}.questionId", "Вопрос повторяется или повреждён. Добавьте его заново.", question.QuestionId));
            ValidateQuestion(question, path, test.Settings?.Navigation == NavigationMode.SharedAndControlled, issues);
        }

        ValidateStructure(test.Structure ?? [], scores, questions, issues);
        ValidateSettings(test.Settings, issues);
        if (issues.Count == 0 && JsonSerializer.SerializeToUtf8Bytes(test, AppJson.Options).Length > MaxSnapshotBytes)
            issues.Add(new("content", "Общий размер опубликованного теста превышает 2 МиБ."));
        return issues;
    }

    private static void ValidateQuestion(Question q, string path, bool managed, List<PublicationIssue> issues) {
        void Add(string field, string message) => issues.Add(new($"{path}.{field}", message, q.QuestionId));
        ContentRules.Validate(q, path, true, issues);
        if ((q.ContentItems is null && string.IsNullOrWhiteSpace(q.Content)) || q.Content?.Length > 8000)
            Add("content", "Укажите текст вопроса от 1 до 8000 символов.");
        if (q.Explanation?.Length > 8000)
            Add("explanation", "Длина объяснения ограничена 8000 символами.");
        if (q.MaxPoints is <= 0 or > 10000)
            Add("maxPoints", "Укажите положительный балл до 10000.");
        if (managed && q.QuestionDurationSeconds is <= 0)
            Add("questionDurationSeconds", "Укажите положительную длительность вопроса в секундах.");

        var presentation = AnswerRules.Presentation(q);
        var mode = AnswerRules.EffectiveRule(q);
        var compatible = q.Kind switch {
            QuestionType.MultipleChoice => mode.Mode is GradingMode.FullOrZero or GradingMode.Proportional or GradingMode.Exact,
            QuestionType.FreeInput => mode.Mode is GradingMode.Manual or GradingMode.Regex,
            _ => mode.Mode is GradingMode.Exact or GradingMode.FullOrZero
        };
        if (!compatible) Add("gradingRule", "Правило проверки не подходит типу вопроса.");

        bool requireChoices = q.Kind is not (QuestionType.FreeInput or QuestionType.Classification);
        bool requireItems = q.Kind is QuestionType.Matching or QuestionType.Classification;
        bool requireCategories = q.Kind == QuestionType.Classification;
        var choicesValid = ValidChoices(presentation.Choices, requireChoices);
        var itemsValid = ValidChoices(presentation.Items, requireItems);
        var categoriesValid = ValidChoices(presentation.Categories, requireCategories);
        if (!choicesValid) Add("choices", "Добавьте от 2 до 60 вариантов ответа и заполните каждый.");
        if (!itemsValid) Add("items", "Добавьте от 2 до 60 элементов и заполните каждый.");
        if (!categoriesValid) Add("categories", "Добавьте от 2 до 60 категорий и назовите каждую.");
        if (q.Kind == QuestionType.Matching && presentation.Choices.Length != presentation.Items.Length)
            Add("items", "Число элементов и вариантов сопоставления должно совпадать.");

        if (q.Kind == QuestionType.FreeInput) {
            if (mode.Mode == GradingMode.Regex) {
                try { _ = AnswerRules.CompileRegex(mode.Pattern ?? string.Empty); }
                catch (ArgumentException) { Add("gradingRule.pattern", "Укажите корректное регулярное выражение."); }
            }
        }
        else if (choicesValid && itemsValid && categoriesValid &&
                 (q.ExpectedAnswer is null || !AnswerRules.IsValid(presentation, q.ExpectedAnswer.Value, complete: true))) {
            Add("expectedAnswer", "Укажите все правильные ответы из вариантов вопроса.");
        }
    }

    private static bool ValidChoices(Choice[] values, bool required) {
        if (values.Length > 60 || (required && values.Length < 2)) return false;
        var ids = new HashSet<Guid>();
        return values.All(choice => choice is not null && choice.Id != Guid.Empty && ids.Add(choice.Id) &&
            !string.IsNullOrWhiteSpace(choice.Text) && choice.Text.Length <= 800);
    }

    private static void ValidateStructure(QuestionSlot[] slots, Dictionary<Guid, decimal> scores, Question[] questions, List<PublicationIssue> issues) {
        if (slots.Length is < 1 or > 100) {
            issues.Add(new("structure", "Составьте вариант из 1–100 вопросов."));
            return;
        }

        var slotIds = new HashSet<Guid>();
        for (var i = 0; i < slots.Length; i++) {
            var slot = slots[i];
            if (slot is null || slot.SlotId == Guid.Empty || !slotIds.Add(slot.SlotId)) {
                issues.Add(new($"structure[{i}].slotId", "Позиция в тесте повторяется. Добавьте её заново."));
                continue;
            }
            if (slot.QuestionDurationSeconds is < 0 or > 86400)
                issues.Add(new($"structure[{i}].questionDurationSeconds", "Ограничьте время на вопрос одними сутками."));
            var candidates = slot.QuestionIds ?? [];
            if (candidates.Length is < 1 or > 100 || (slot.Kind == SlotKind.Fixed && candidates.Length != 1)
                || candidates.Distinct().Count() != candidates.Length || candidates.Any(id => !scores.ContainsKey(id))) {
                issues.Add(new($"structure[{i}].questionIds", "Выберите подходящие вопросы из теста."));
            }
            else if (slot.Kind == SlotKind.Random && candidates.Any(id => scores[id] != scores[candidates[0]])) {
                issues.Add(new($"structure[{i}].questionIds", "Для случайного выбора нужны вопросы с одинаковым баллом."));
            }
            else if (slot.Filter is { } filter && (slot.Kind != SlotKind.Random ||
                !candidates.ToHashSet().SetEquals(questions.Where(q => q is not null && q.MaxPoints == filter.Points &&
                    (string.IsNullOrEmpty(filter.Category) || q.Category?.Trim() == filter.Category)).Select(q => q.QuestionId)))) {
                issues.Add(new($"structure[{i}].questionIds", "Обновите выбор вопросов по фильтру."));
            }
        }
        if (!issues.Any(issue => issue.Path.StartsWith("structure[", StringComparison.Ordinal)) &&
            !SlotAssignment.TryAssign(slots.Select(slot => slot.QuestionIds!).ToArray(), out _))
            issues.Add(new("structure", "Вопросы в варианте не должны повторяться. Расширьте выбор в группах или уберите повторяющиеся вопросы."));
    }

    private static void ValidateSettings(TestSettings? settings, List<PublicationIssue> issues) {
        if (settings is null) {
            issues.Add(new("settings", "Заполните настройки теста."));
            return;
        }
        if (settings.Navigation != NavigationMode.SharedAndControlled && settings.AttemptDurationSeconds is < 1 or > 86400)
            issues.Add(new("settings.attemptDurationSeconds", "Укажите длительность от секунды до суток."));
        var resultVisibility = settings.EffectiveResultVisibility;
        if ((resultVisibility.Mode == ResultVisibilityMode.VisibleAfterDate) != (resultVisibility.At is not null))
            issues.Add(new("settings.resultVisibility.at", "Укажите дату для отложенного показа результата."));
        var correctVisibility = settings.EffectiveCorrectAnswersVisibility;
        if ((correctVisibility.Mode == CorrectAnswersVisibilityMode.AfterDate) != (correctVisibility.At is not null))
            issues.Add(new("settings.correctAnswersVisibility.at", "Укажите дату для отложенного показа разбора."));
    }
}