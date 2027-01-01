using Makej.Api.Models;

namespace Makej.Api.Features.Jobs.GetJob;

public record JobTaskResponse(
    Guid Id,
    string Name,
    DateOnly? DueDate,
    JobTaskStatus Status,
    DateTime CreatedAt,
    Guid? AssigneeId
);
