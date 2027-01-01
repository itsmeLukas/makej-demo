using System.ComponentModel.DataAnnotations;

namespace Makej.Api.Features.AiCommands.InterpretCommand;

public sealed record InterpretCommandRequest(
    [Required]
    // Fixed API ceiling; AiOptions.MaxInputLength can only make it stricter.
    [StringLength(2000)]
    string Text
);
