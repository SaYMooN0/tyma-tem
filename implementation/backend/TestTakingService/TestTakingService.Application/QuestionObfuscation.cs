using System.Text;
using Shared.Domain.Tests;
using TestTakingService.Core;

namespace TestTakingService.Application;

internal static class QuestionObfuscation
{
    // Only transform display text in the HTTP response. IDs, answers and attachment references stay intact.
    internal static QuestionView Encode(QuestionView question) {
        var presentation = question.AnswerPresentation;
        return question with {
            Content = EncodeText(question.Content),
            ContentItems = question.ContentItems?.Select(EncodeBlock).ToArray(),
            AnswerPresentation = presentation with {
                Choices = presentation.Choices.Select(EncodeChoice).ToArray(),
                Items = presentation.Items.Select(EncodeChoice).ToArray(),
                Categories = presentation.Categories.Select(EncodeChoice).ToArray()
            }
        };
    }

    private static Choice EncodeChoice(Choice choice) => choice with {
        Text = choice.Text is null ? null : EncodeText(choice.Text),
        Block = choice.Block is null ? null : EncodeBlock(choice.Block)
    };

    private static ContentItem EncodeBlock(ContentItem block) => block switch {
        TextItem text => text with { Data = new(EncodeText(text.Data.Html)) },
        FormulaItem formula => formula with { Data = new(EncodeText(formula.Data.Latex)) },
        MermaidItem diagram => diagram with { Data = new(EncodeText(diagram.Data.Source)) },
        CodeItem code => code with { Data = code.Data with { Code = EncodeText(code.Data.Code) } },
        AttachmentItem => block,
        _ => throw new InvalidDataException("Unknown question block type.")
    };

    private static string EncodeText(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
}