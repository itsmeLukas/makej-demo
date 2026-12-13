using Makej.Api.Shared.Interfaces;

namespace Makej.Api.Models;

public class Job : IAuditableEntity
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Name { get; private set; }
    public string? Description { get; private set; }
    public JobStatus Status { get; private set; } = JobStatus.Active;
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; private set; }
    private readonly List<JobTask> _jobTasks = [];

    public IReadOnlyCollection<JobTask> JobTasks
        => _jobTasks.AsReadOnly();


    public Job(string name, string? description = null)
    {
        ValidateName(name);
        ValidateDescription(description);
        Name = name;
        Description = description;
    }

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException(
                "Job name cannot be empty.", nameof(name));
        }
        if (name.Length > 100)
        {
            throw new ArgumentException(
                "Job name cannot exceed 100 characters.", nameof(name));
        }
    }

    private static void ValidateDescription(string? description)
    {
        if (description?.Length > 1000)
        {
            throw new ArgumentException(
                "Job description cannot exceed 1000 characters.", nameof(description));
        }
    }

    public void UpdateDetails(string name, string? description)
    {
        ValidateName(name);
        ValidateDescription(description);
        Name = name;
        Description = description;
    }
}