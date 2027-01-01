using Makej.Api.Shared.Interfaces;

namespace Makej.Api.Models;

public class JobTask : IAuditableEntity
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid JobId { get; private set; }
    public string Name { get; private set; }
    public DateOnly? DueDate { get; private set; }
    public JobTaskStatus Status { get; private set; } = JobTaskStatus.Pending;
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; private set; }
    public Guid? AssigneeId { get; private set; }

    public JobTask(Guid jobId, string name, DateOnly? dueDate = null, Guid? assigneeId = null)
    {
        ValidateJobId(jobId);
        ValidateName(name);
        ValidateAssigneeId(assigneeId);
        JobId = jobId;
        Name = name;
        DueDate = dueDate;
        AssigneeId = assigneeId;
    }

    private static void ValidateAssigneeId(Guid? id)
    {
        if (id == Guid.Empty)
            throw new ArgumentException(
                    "AssigneeId cannot be empty.", nameof(id));
    }

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException(
                "JobTask name cannot be empty.", nameof(name));
        }
        if (name.Length > 200)
        {
            throw new ArgumentException(
                "JobTask name cannot exceed 200 characters.", nameof(name));
        }
    }

    private static void ValidateJobId(Guid jobId)
    {
        if (jobId == Guid.Empty)
        {
            throw new ArgumentException(
                "JobId can not be empty.", nameof(jobId));
        }
    }

    public void UpdateDetails(string name, DateOnly? dueDate, Guid? assigneeId)
    {
        ValidateName(name);
        ValidateAssigneeId(assigneeId);
        Name = name;
        DueDate = dueDate;
        AssigneeId = assigneeId;
    }

    public void Complete()
    {
        if (Status == JobTaskStatus.Pending || Status == JobTaskStatus.InProgress)
        {
            Status = JobTaskStatus.Completed;
        }
    }
}