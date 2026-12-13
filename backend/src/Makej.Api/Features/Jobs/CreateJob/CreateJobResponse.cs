using Makej.Api.Models;

namespace Makej.Api.Features.Jobs.CreateJob;

public record CreateJobResponse(
    Guid Id,
    string Name,
    string? Description,
    JobStatus Status,
    DateTime CreatedAt
);
