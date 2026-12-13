using Makej.Api.Models;

namespace Makej.Api.Features.Jobs.GetJobs;

public record GetJobsResponse(
    Guid Id,
    string Name,
    string? Description,
    JobStatus Status,
    DateTime CreatedAt
);
