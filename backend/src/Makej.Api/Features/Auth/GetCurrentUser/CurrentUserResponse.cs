namespace Makej.Api.Features.Auth.GetCurrentUser;

public sealed record CurrentUserResponse(
    Guid Id,
    string UserName
);
