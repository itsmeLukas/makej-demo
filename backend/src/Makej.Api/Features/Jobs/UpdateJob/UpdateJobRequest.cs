using System.ComponentModel.DataAnnotations;

namespace Makej.Api.Features.Jobs.UpdateJob;

public record UpdateJobRequest(
    [Required]
    [StringLength(100)]
    string Name,
    [StringLength(1000)]
    string? Description
);
