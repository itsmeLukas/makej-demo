using System.ComponentModel.DataAnnotations;

namespace Makej.Api.Features.JobTasks.CreateJobTask;

public record CreateJobTaskRequest(
    [Required]
    [StringLength(200)]
    string Name,
    DateOnly? DueDate,
    Guid? AssigneeId
);
