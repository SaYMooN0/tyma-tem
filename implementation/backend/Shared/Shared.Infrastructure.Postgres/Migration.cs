namespace Shared.Infrastructure.Postgres;

public sealed record Migration(
    string Name,
    string Sql
);