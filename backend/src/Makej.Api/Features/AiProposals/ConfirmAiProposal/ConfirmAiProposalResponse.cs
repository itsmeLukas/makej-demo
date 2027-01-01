using Makej.Api.Models.AiProposals;

namespace Makej.Api.Features.AiProposals.ConfirmAiProposal;

public record ConfirmAiProposalResponse
(
    Guid CreatedEntityId,
    AiActionType ActionType
);
