using IdentityService.Core;
using Shared.Domain.Errors;
using Shared.Domain.Ids;

namespace IdentityService.Tests;

public sealed class IdentityValueTests
{
    [Test]
    public async Task FullNameCountsUnicodeLettersRatherThanUtf16CodeUnits() {
        await Assert.That(NamePart.Parse(string.Concat(Enumerable.Repeat("𐐀", 100))).Value).IsTypeOf<Ok<NamePart>>();
        await Assert.That(NamePart.Parse(string.Concat(Enumerable.Repeat("𐐀", 101))).Value).IsTypeOf<Err>();
    }

    [Test]
    [Arguments("")]
    [Arguments("Иван-Иван")]
    [Arguments(" Иван")]
    [Arguments("Иван2")]
    public async Task NameRejectsCharactersOtherThanLetters(string name) {
        await Assert.That(NamePart.Parse(name).Value).IsTypeOf<Err>();
    }

    [Test]
    [Arguments("эфбо-01-24", "ЭФБО-01-24")]
    [Arguments("ЭФБО–01–24", null)]
    [Arguments("ЭФБО-١١-24", null)]
    [Arguments("ФБО-01-24", null)]
    public async Task GroupCodeUsesCanonicalLettersAndAsciiDigits(string input, string? expected) {
        GroupId.TryCreate(input, out var group);
        await Assert.That(group?.Value).IsEqualTo(expected);
    }

    [Test]
    public async Task LoginMatchesWithoutCaseOrUnicodeNormalizationDifferences() {
        await Assert.That(LoginName.Parse(" E\u0301LÈVE ").Value).IsEqualTo(LoginName.Parse("élève").Value);
    }
}