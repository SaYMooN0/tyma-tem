namespace IdentityService.Core;

public sealed record PersonName(
    NamePart FirstName,
    NamePart LastName,
    NamePart MiddleName
);