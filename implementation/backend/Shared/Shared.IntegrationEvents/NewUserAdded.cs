using Shared.Domain.Users;
using Shared.Domain;

namespace Shared.IntegrationEvents;

public sealed record NewUserAdded(
    Guid UserId,
    UserRole Role,
    string? GroupId
) : IntegrationEvent;