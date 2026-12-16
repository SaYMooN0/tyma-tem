using Npgsql;
using Shared.Domain.Errors;
using Shared.IntegrationEvents;

namespace TestsStorageService.Database;

public interface ITestPublicationStore
{
    Task<ErrOrNothing> Apply(NpgsqlConnection db, NpgsqlTransaction tx, TestPublicationRequested request, CancellationToken ct);
}