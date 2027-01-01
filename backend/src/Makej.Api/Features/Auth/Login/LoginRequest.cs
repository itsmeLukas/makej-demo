using System.ComponentModel.DataAnnotations;

namespace Makej.Api.Features.Auth.Login;

public sealed record LoginRequest(
    [Required]
    [StringLength(LoginRequest.MaxUserNameLength)]
    string UserName,
    [Required]
    [StringLength(LoginRequest.MaxPasswordLength)]
    string Password
)
{
    internal const int MaxUserNameLength = 256;
    internal const int MaxPasswordLength = 256;
}
