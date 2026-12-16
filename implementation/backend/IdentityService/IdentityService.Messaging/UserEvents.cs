using IdentityService.Core;
using Shared.IntegrationEvents;

namespace IdentityService.Messaging;

public static class UserEvents
{
    public static NewUserAdded RegisteredUser(UserProfile profile) =>
        new(profile.Id.Value, profile.Role, profile.Group?.Value);
}