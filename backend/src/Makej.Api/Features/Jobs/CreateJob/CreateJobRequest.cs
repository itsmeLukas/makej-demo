using System.ComponentModel.DataAnnotations;

namespace Makej.Api.Features.Jobs.CreateJob;

public record CreateJobRequest(
    [Required]
    [StringLength(100)]
    string Name,
    [StringLength(1000)]
    string? Description
);

