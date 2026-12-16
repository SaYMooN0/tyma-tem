using Shared.Domain.Errors;

namespace TestsStorageService.Core;

public static class PublishedTestErrors
{
    public static Err NotFound { get; } = new(ErrKind.NotFound, "test_not_found", "Версия теста недоступна.");
}