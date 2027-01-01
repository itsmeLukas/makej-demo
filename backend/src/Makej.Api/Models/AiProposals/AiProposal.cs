namespace Makej.Api.Models.AiProposals;

public class AiProposal
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OwnerUserId { get; private set; }
    public AiActionType ActionType { get; private set; } = AiActionType.CreateJob;
    public string Name { get; private set; }
    public string? Description { get; private set; }
    public AiProposalStatus Status { get; private set; } = AiProposalStatus.Pending;
    public DateTime CreatedAt { get; private set; }
    public DateTime ExpiresAt { get; private set; }
    public Guid? CreatedEntityId { get; private set; }


    public AiProposal(Guid ownerUserId, string name, string? description, DateTime createdAt)
    {
        ValidateOwnerUserId(ownerUserId);
        ValidateName(name);
        ValidateDescription(description);
        ValidateCreatedAt(createdAt);
        CreatedAt = createdAt;
        ExpiresAt = CreatedAt.AddMinutes(10);
        OwnerUserId = ownerUserId;
        Name = name.Trim();
        Description = description?.Trim();
    }

    private static void ValidateOwnerUserId(Guid ownerUserId)
    {
        if (ownerUserId == Guid.Empty)
            throw new ArgumentException(
                "OwnerUserId cannot be empty.", nameof(ownerUserId));
    }

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException(
                "AiProposal name cannot be empty.", nameof(name));
        }
        if (name.Length > 100)
        {
            throw new ArgumentException(
                "AiProposal name cannot exceed 100 characters.", nameof(name));
        }
    }

    private static void ValidateDescription(string? description)
    {
        if (description?.Length > 1000)
        {
            throw new ArgumentException(
                "AiProposal description cannot exceed 1000 characters.", nameof(description));
        }
    }

    private static void ValidateCreatedAt(DateTime createdAt)
    {
        if (createdAt.Kind != DateTimeKind.Utc)
            throw new ArgumentException(
                "CreatedAt must be UTC.", nameof(createdAt));
    }

    public bool IsExpired(DateTime utcNow) => utcNow >= ExpiresAt;

    public void Confirm(Guid createdEntityId, DateTime utcNow)
    {
        if (IsExpired(utcNow))
            throw new InvalidOperationException("AI proposal has expired.");

        if (Status != AiProposalStatus.Pending)
            throw new InvalidOperationException();

        if (createdEntityId == Guid.Empty)
            throw new ArgumentException("CreatedEntityId cannot be empty.", nameof(createdEntityId));

        CreatedEntityId = createdEntityId;
        Status = AiProposalStatus.Confirmed;
    }

    public void Cancel()
    {
        if (Status == AiProposalStatus.Pending)
            Status = AiProposalStatus.Cancelled;
        else
            throw new InvalidOperationException();
    }
}
