using System.Text.Json;
using Dapper;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Domain.Tests.Rules;
using Shared.Domain.Tests;
using Shared.Infrastructure.Postgres;
using Shared.IntegrationEvents;
using Shared.WebApplication.Results;
using TestsCreationService.Core;
using TestsCreationService.Database;
using TestsStorageService.Core;
using TestsStorageService.Database;

namespace Platform.Tests;

public sealed class ContentTests
{
    private static FileReference File(string mime) => new(Guid.NewGuid(), "проверка.txt", mime, 42);

    [Test]
    public async Task LegacyTestMetadataIsIgnoredWhenReadingAndSaving() {
        var test = PublicationRules.ReadStored("""{"name":"Тест","description":"Текст","color":"#fff"}""", false);
        var saved = JsonSerializer.SerializeToElement(test, AppJson.Options);
        await Assert.That(saved.GetProperty("name").GetString()).IsEqualTo("Тест");
        await Assert.That(saved.TryGetProperty("description", out _)).IsFalse();
        await Assert.That(saved.TryGetProperty("color", out _)).IsFalse();
    }

    [Test]
    public async Task CoverAndChoicesPreserveImagesAndRejectFilesInAnswers() {
        var test = Content(new TextItem("body", new("Задание")));
        var image = File("image/png");
        var first = new Choice(Guid.NewGuid(), "Рисунок", new ImageItem("image", new(image)));
        var question = test.Questions![0] with {
            Kind = QuestionType.SingleChoice,
            Choices = [first, new(Guid.NewGuid(), "Второй")],
            ExpectedAnswer = JsonSerializer.SerializeToElement(first.Id)
        };
        test = test with { Cover = new(File: File("image/jpeg")), Questions = [question] };
        var snapshot = PublicationRules.ReadStored(AppJson.Write(test), true);
        await Assert.That(PublicationRules.Check(snapshot) is Ok).IsTrue();
        await Assert.That(ContentRules.Attachments(snapshot).Count()).IsEqualTo(2);
        var variant = VariantGenerator.Generate(TestId.Create(Guid.NewGuid()), Guid.NewGuid(), 1, snapshot)[0];
        await Assert.That(variant.Questions[0].AnswerPresentation.Choices[0].Block).IsEqualTo(first.Block);
        var invalid = question with { Choices = [first with { Block = new FileItem("file", new(image)) }] };
        await Assert.That(ContentRules.CheckDraft(test with { Questions = [invalid] }) is Err).IsTrue();
        await Assert.That(ContentRules.CheckDraft(test with { Cover = new("unknown") }) is Err).IsTrue();
    }

    [Test]
    [Arguments("hills")]
    [Arguments("orbit")]
    [Arguments("waves")]
    [Arguments("steps")]
    [Arguments("arches")]
    [Arguments("prism")]
    [Arguments("diamonds")]
    public async Task CoverPresetsSurviveDraftAndPublication(string preset) {
        var test = Content(new TextItem("body", new("Задание"))) with { Cover = new(preset) };
        await Assert.That(ContentRules.CheckDraft(test) is Ok).IsTrue();
        var snapshot = PublicationRules.ReadStored(AppJson.Write(test), true);
        await Assert.That(snapshot.Cover).IsEqualTo(test.Cover);
        await Assert.That(PublicationRules.Check(snapshot) is Ok).IsTrue();
        var mixed = test with { Cover = new(preset, File("image/png")) };
        await Assert.That(ContentRules.CheckDraft(mixed) is Err).IsTrue();
        await Assert.That(PublicationRules.Check(mixed) is Err).IsTrue();
    }

    [Test]
    public async Task DraftNameMustBeNonBlankAndAtMost200Characters() {
        var test = new TestContent(Name: "Тест", Questions: [], Structure: [], Settings: new(), Cover: new("hills"));
        await Assert.That(ContentRules.CheckDraft(test) is Ok).IsTrue();
        await Assert.That(ContentRules.CheckDraft(test with { Name = "   " }) is Err).IsTrue();
        await Assert.That(ContentRules.CheckDraft(test with { Name = new string('x', 201) }) is Err).IsTrue();
    }

    private static TestContent Content(params ContentItem[] items) {
        var question = new Question(Guid.NewGuid(), null, 2, QuestionType.FreeInput, ContentItems: items);
        return new("Блоки", Questions: [question], Structure: [new(Guid.NewGuid(), SlotKind.Fixed, [question.QuestionId])],
            Settings: new());
    }

    [Test]
    public async Task FlatResponseIncludesOnlyRootDiscriminatorAndMapsErrors() {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        async Task<JsonElement> Read(IResult result, int status) {
            var http = new DefaultHttpContext { RequestServices = services };
            using var buffer = new MemoryStream();
            http.Response.Body = buffer;
            await result.ExecuteAsync(http);
            await Assert.That(http.Response.StatusCode).IsEqualTo(status);
            var json = JsonSerializer.Deserialize<JsonElement>(buffer.ToArray());
            await Assert.That(json.EnumerateObject().First().Name).IsEqualTo("isOk");
            return json;
        }

        var created = await Read(ApiSuccess.Created("/drafts/test", new { content = new { text = "test" } }), 201);
        await Assert.That(created.GetProperty("isOk").GetBoolean()).IsTrue();
        await Assert.That(created.GetProperty("content").TryGetProperty("isOk", out _)).IsFalse();
        var list = await Read(ApiSuccess.Items(new[] { "test" }), 200);
        await Assert.That(list.GetProperty("items").GetArrayLength()).IsEqualTo(1);
        var failure = await Read(ApiError.Result(new Err(ErrKind.Validation, "validation_failed", "Ошибка",
            new Dictionary<string, string[]> { ["login"] = ["Проверьте логин."] })), 422);
        await Assert.That(failure.GetProperty("isOk").GetBoolean()).IsFalse();
        await Assert.That(failure.GetProperty("errKey").GetString()).IsEqualTo("ValidationFailed");
        await Assert.That(failure.GetProperty("fields").GetProperty("login").GetArrayLength()).IsEqualTo(1);
    }

    [Test]
    [Arguments("<p onclick=\"alert(1)\">x</p>")]
    [Arguments("<script>bad</script>")]
    [Arguments("<a href=\"javascript:alert(1)\">bad</a>")]
    [Arguments("<a href=\"data:text/html,test\">bad</a>")]
    [Arguments("<h4>broken</h4>")]
    [Arguments("<b>broken")]
    public async Task UnsafeMarkupAndInvalidFilesFailTogether(string html) {
        var test = Content(new TextItem("a", new(html)), new ImageItem("b", new(File("text/html"))),
            new CodeItem("c", new("x", "invalid")), new FileItem("d", new(File("text/plain") with { Size = 20_000_000 })));
        var result = ContentRules.CheckDraft(test);
        await Assert.That(result is Err { Details.Count: 4 }).IsTrue();
    }

    [Test]
    public async Task EmptyPlaceholderAllowedOnlyInDraft() {
        var test = Content(new ImageItem("image", new(null)));
        await Assert.That(ContentRules.CheckDraft(test) is Ok).IsTrue();
        await Assert.That(PublicationRules.Check(test) is Err).IsTrue();
    }

    [Test]
    public async Task DraftListCountsOneQuestionPerSlotAndOnlyIncludesOwnMetadata(CancellationToken ct) {
        var connectionString = Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(connectionString)) Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        var schema = "draft_list_" + Guid.NewGuid().ToString("N");
        await using var db = new PlatformDatabase(connectionString!, schema);
        var registrations = new ServiceCollection().AddSingleton(db).AddSingleton(TimeProvider.System);
        TestsCreationService.Database.DependencyInjection.AddDatabase(registrations);
        await using var services = registrations.BuildServiceProvider();
        try {
            await db.Migrate(services.GetServices<Migration>(), ct);
            var drafts = services.GetRequiredService<IDrafts>();
            var author = UserId.Create(Guid.NewGuid());
            var id = await drafts.Create(author, "Свой", ct);
            await drafts.Create(UserId.Create(Guid.NewGuid()), "Чужой", ct);
            var empty = (await drafts.List(author, ct)).Single();
            await Assert.That(empty.DraftTestId).IsEqualTo(id);
            await Assert.That(empty.Cover).IsEqualTo(new TestCover("hills"));
            await Assert.That(empty.BankQuestionCount).IsEqualTo(0);
            await Assert.That(empty.VariantQuestionCount).IsEqualTo(0);
            await Assert.That(empty.AttemptDurationSeconds).IsEqualTo(1200);
            await Assert.That(empty.CreatedAt).IsEqualTo(empty.UpdatedAt);

            var content = Content(new TextItem("body", new("Скрытый текст вопроса")));
            var first = content.Questions!.Single();
            var second = first with { QuestionId = Guid.NewGuid() };
            var third = first with { QuestionId = Guid.NewGuid() };
            var test = content with {
                Questions = [first, second, third],
                Structure = [
                    new(Guid.NewGuid(), SlotKind.Fixed, [first.QuestionId]),
                    new(Guid.NewGuid(), SlotKind.Random, [second.QuestionId, third.QuestionId])
                ],
                Settings = new(NavigationMode.OnlyForward, AttemptDurationSeconds: 95)
            };
            var saved = Value(await drafts.Save(id, author, test, 1, ct));
            var card = (await drafts.List(author, ct)).Single();
            await Assert.That(card.CreatedAt).IsEqualTo(empty.CreatedAt);
            await Assert.That(card.UpdatedAt >= card.CreatedAt).IsTrue();
            await Assert.That(card.BankQuestionCount).IsEqualTo(3);
            await Assert.That(card.VariantQuestionCount).IsEqualTo(2);
            await Assert.That(card.Navigation).IsEqualTo(NavigationMode.OnlyForward);
            await Assert.That(card.AttemptDurationSeconds).IsEqualTo(95);
            var json = JsonSerializer.SerializeToElement(card, AppJson.Options);
            await Assert.That(json.TryGetProperty("content", out _)).IsFalse();
            await Assert.That(json.TryGetProperty("questions", out _)).IsFalse();
            var managed = test with { Settings = new(NavigationMode.SharedAndControlled) };
            _ = Value(await drafts.Save(id, author, managed, saved.Revision, ct));
            await Assert.That((await drafts.List(author, ct)).Single().AttemptDurationSeconds).IsNull();
        }
        finally {
            await using var cleanup = new NpgsqlConnection(connectionString);
            await cleanup.OpenAsync(CancellationToken.None);
            await cleanup.ExecuteAsync($"DROP SCHEMA IF EXISTS {schema} CASCADE");
        }
    }

    [Test]
    public async Task PostgresPublicationKeepsOrderedBlocksAndGrantsFileAccessAfterPublication(CancellationToken ct) {
        var connectionString = Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(connectionString)) Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        var schema = "content_test_" + Guid.NewGuid().ToString("N");
        await using var db = new PlatformDatabase(connectionString!, schema);
        var registrations = new ServiceCollection().AddSingleton(db).AddSingleton(TimeProvider.System);
        TestsCreationService.Database.DependencyInjection.AddDatabase(registrations);
        TestsStorageService.Database.DependencyInjection.AddDatabase(registrations);
        await using var services = registrations.BuildServiceProvider();

        try {
            await db.Migrate(services.GetServices<Migration>(), ct);
            await db.Migrate(services.GetServices<Migration>(), ct);
            var drafts = services.GetRequiredService<IDrafts>();
            var files = services.GetRequiredService<IAttachments>();
            var tests = services.GetRequiredService<IPublishedTests>();
            var author = UserId.Create(Guid.NewGuid());
            var other = UserId.Create(Guid.NewGuid());
            var image = File("image/png");
            var audio = File("audio/mpeg");
            var download = File("application/octet-stream");
            var test = Content(
                new TextItem("1", new("<h1>Тема</h1><p><a href=\"https://example.org\" target=\"_blank\" rel=\"noopener noreferrer\">x</a><br>&nbsp;y</p>")),
                new ImageItem("2", new(image)), new AudioItem("3", new(audio)),
                new FormulaItem("4", new("x^2")), new MermaidItem("5", new("graph LR;A-->B")),
                new CodeItem("6", new("print(42)", "python")), new FileItem("7", new(download)));
            await files.Register(author, image, "image", ct);
            await files.Register(author, audio, "audio", ct);
            await files.Register(author, download, "file", ct);
            var draft = await drafts.Create(author, "Блоки", ct);
            var copy = await drafts.Create(other, "Блоки", ct);
            await Assert.That(await drafts.Save(copy, other, test, 1, ct) is Err { Code: "invalid_attachment" }).IsTrue();
            await Assert.That(await files.Find(other, image.ObjectKey, ct)).IsNull();
            var forged = Content(new FileItem("1", new(download with { FileName = "forged.txt" })));
            await Assert.That(await drafts.Save(draft, author, forged, 1, ct) is Err).IsTrue();
            var saved = Value(await drafts.Save(draft, author, test, 1, ct));
            var loaded = Value(await drafts.Find(draft, author, ct));
            await Assert.That(AppJson.Write(loaded.Content)).IsEqualTo(AppJson.Write(test));
            var publication = Value(await drafts.Publish(draft, author, saved.Revision, ct));
            await Assert.That(Value(await drafts.Publish(draft, author, saved.Revision, ct))).IsEqualTo(publication);
            _ = Value(await drafts.Save(draft, author, Content(new TextItem("1", new("<p>Новая версия</p>"))), saved.Revision, ct));

            await using var connection = await db.Open(ct);
            await using var tx = await connection.BeginTransactionAsync(ct);
            var payload = (await Outbox.ReadPending(connection, tx, ct)).Single().Payload;
            var request = (TestPublicationRequested)EventEnvelope.Parse(payload).Body;
            await Assert.That(request.DraftCreatedAt).IsNotNull();
            var store = services.GetRequiredService<ITestPublicationStore>();
            await Assert.That(await store.Apply(connection, tx, request, ct) is Ok).IsTrue();
            await Assert.That(await store.Apply(connection, tx, request, ct) is Ok).IsTrue();
            var published = (TestCreated)EventEnvelope.Parse((await Outbox.ReadPending(connection, tx, ct)).Last().Payload).Body;
            await services.GetRequiredService<IDraftPublicationProjection>().Apply(connection, tx, published, ct);
            await tx.CommitAsync(ct);

            await Assert.That(await files.Find(other, image.ObjectKey, ct)).IsEqualTo(image);
            await Assert.That(await drafts.Save(copy, other, test, 1, ct) is Ok<DraftDetails>).IsTrue();
            var card = (await tests.List(false, ct)).Single();
            await Assert.That(card.AttemptDurationSeconds).IsEqualTo(1200);
            await Assert.That(card.AllowAnswerEditing).IsTrue();
            await Assert.That(card.Navigation).IsEqualTo(NavigationMode.FreeNavigation);
            var invalid = await tests.Variants(published.TestId, Guid.Empty, 0, ct);
            await Assert.That(invalid is Err { Details.Count: 2 }).IsTrue();
            var item = (await tests.SearchBank("print(42)", 0, 10, ct)).Single();
            await Assert.That(AppJson.Write(item.Question.ContentItems)).IsEqualTo(AppJson.Write(test.Questions![0].ContentItems));
            await Assert.That(item.Question.BankSource).IsEqualTo(new BankSource(published.TestId.Value, item.Question.QuestionId));
            await Assert.That(published is { FirstQuestionCount: 1, FirstBankCount: 0 }).IsTrue();
            var imported = item.Question with { QuestionId = Guid.NewGuid(), Category = "Отредактирован" };
            var invalidSource = imported with { QuestionId = Guid.NewGuid(), BankSource = new(Guid.NewGuid(), Guid.NewGuid()) };
            var reused = test with {
                Questions = [imported, invalidSource, test.Questions![0]],
                Structure = [new(Guid.NewGuid(), SlotKind.Fixed, [imported.QuestionId])]
            };
            await using (var nextTx = await connection.BeginTransactionAsync(ct)) {
                var second = request with { PublicationId = Guid.NewGuid(), DraftTestId = copy, Content = reused };
                await Assert.That(await store.Apply(connection, nextTx, second, ct) is Ok).IsTrue();
                var created = (TestCreated)EventEnvelope.Parse((await Outbox.ReadPending(connection, nextTx, ct)).Last().Payload).Body;
                await Assert.That(created is { FirstQuestionCount: 3, FirstBankCount: 1 }).IsTrue();
                var again = second with { PublicationId = Guid.NewGuid(), DraftRevision = 3 };
                await Assert.That(await store.Apply(connection, nextTx, again, ct) is Ok).IsTrue();
                var repeat = (TestCreated)EventEnvelope.Parse((await Outbox.ReadPending(connection, nextTx, ct)).Last().Payload).Body;
                await Assert.That(repeat is { FirstQuestionCount: null, FirstBankCount: null }).IsTrue();
                await nextTx.CommitAsync(ct);
            }
            var variant = Value(await tests.Variants(published.TestId, Guid.NewGuid(), 1, ct)).Variants.Single();
            await Assert.That(AppJson.Write(variant.Questions.Single().ContentItems)).IsEqualTo(AppJson.Write(item.Question.ContentItems));
        }
        finally {
            await using var cleanup = new NpgsqlConnection(connectionString);
            await cleanup.OpenAsync(CancellationToken.None);
            await cleanup.ExecuteAsync($"DROP SCHEMA IF EXISTS {schema} CASCADE");
        }
    }

    private static T Value<T>(ErrOr<T> result) =>
        result is Ok<T> ok ? ok.Value : throw new InvalidOperationException($"Unexpected error {result}");
}