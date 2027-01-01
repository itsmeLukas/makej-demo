using System.ComponentModel.DataAnnotations;

namespace Makej.Api.Features.JobTasks.UpdateJobTask;

public record UpdateJobTaskRequest(
    [Required]
    [StringLength(200)]
    string Name,
    DateOnly? DueDate,
    Guid? AssigneeId
);
