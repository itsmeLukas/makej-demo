namespace Makej.Api.Features.AiCommands;

public sealed record CommandResult
{
    public required CommandOutcome Outcome { get; init; }
    public string? Name { get; init; }
    public string? Description { get; init; }
}
