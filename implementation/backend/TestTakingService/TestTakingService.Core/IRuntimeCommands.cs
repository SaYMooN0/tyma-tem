using Shared.Domain.Errors;
using Shared.Domain.Ids;

namespace TestTakingService.Core;

public interface IRuntimeCommands
{
    Task<ErrOr<RuntimeView>> ChangeRun(Guid session, UserId teacher, RunInstruction instruction, CancellationToken ct);
    Task<ErrOr<Guid>> Admit(UserId student, string? code, Guid? session, CancellationToken ct);
}