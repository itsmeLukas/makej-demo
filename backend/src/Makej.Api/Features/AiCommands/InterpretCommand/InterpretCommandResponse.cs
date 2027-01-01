namespace Makej.Api.Features.AiCommands.InterpretCommand;

public sealed record InterpretCommandResponse(
    CommandOutcome Outcome,
    Guid? ProposalId,
    string? Name,
    string? Description,
    DateTime? ExpiresAt
);
