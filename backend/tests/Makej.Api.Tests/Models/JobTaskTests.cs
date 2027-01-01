using Makej.Api.Models;

namespace Makej.Api.Tests.Models;

public class JobTaskTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateJobTask_WhenNameIsInvalid_ThrowsArgumentException(string? name)
    {
        // Act & Assert
        var exception = Assert.Throws<ArgumentException>(() => new JobTask(Guid.NewGuid(), name!));
        Assert.Equal("name", exception.ParamName);
    }

    [Fact]
    public void CreateJobTask_WhenJobIdIsEmpty_ThrowsArgumentException()
    {
        // Act & Assert
        var exception = Assert.Throws<ArgumentException>(
            () => new JobTask(Guid.Empty, "test"));

        Assert.Equal("jobId", exception.ParamName);
    }

    [Fact]
    public void CreateJobTask_WithNameOf200Characters_CreatesTask()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var name = new string('N', 200);

        // Act
        var task = new JobTask(jobId, name);

        // Assert
        Assert.Equal(name, task.Name);
        Assert.Equal(jobId, task.JobId);
    }

    [Fact]
    public void CreateJobTask_WithNameOf201Characters_ThrowsArgumentException()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var name = new string('N', 201);

        // Act & Assert
        var exception = Assert.Throws<ArgumentException>(() => new JobTask(jobId, name));
        Assert.Equal("name", exception.ParamName);
    }

    [Fact]
    public void UpdateDetails_WithNameOf200Characters_UpdatesTask()
    {
        // Arrange
        var task = new JobTask(Guid.NewGuid(), "Original task");
        var name = new string('N', 200);
        var dueDate = new DateOnly(2026, 12, 20);

        // Act
        task.UpdateDetails(name, dueDate, null);

        // Assert
        Assert.Equal(name, task.Name);
        Assert.Equal(dueDate, task.DueDate);
    }

    [Fact]
    public void UpdateDetails_WithNameOf201Characters_ThrowsAndPreservesDetails()
    {
        // Arrange
        var originalDueDate = new DateOnly(2026, 12, 10);
        var task = new JobTask(Guid.NewGuid(), "Original task", originalDueDate);
        var invalidName = new string('N', 201);

        // Act & Assert
        var exception = Assert.Throws<ArgumentException>(() =>
            task.UpdateDetails(invalidName, new DateOnly(2026, 12, 20), null));

        Assert.Equal("name", exception.ParamName);
        Assert.Equal("Original task", task.Name);
        Assert.Equal(originalDueDate, task.DueDate);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void UpdateDetails_WithInvalidName_ThrowsAndPreservesDetails(string? name)
    {
        // Arrange
        var originalDueDate = new DateOnly(2026, 12, 10);
        var task = new JobTask(Guid.NewGuid(), "Original task", originalDueDate);

        // Act & Assert
        var exception = Assert.Throws<ArgumentException>(() =>
            task.UpdateDetails(name!, null, null));

        Assert.Equal("name", exception.ParamName);
        Assert.Equal("Original task", task.Name);
        Assert.Equal(originalDueDate, task.DueDate);
    }

    [Fact]
    public void CreateJobTask_WithEmptyAssigneeId_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new JobTask(Guid.NewGuid(), "Task", assigneeId: Guid.Empty));
    }

    [Fact]
    public void UpdateDetails_WithEmptyAssigneeId_ThrowsAndPreservesDetails()
    {
        var memberId = Guid.NewGuid();
        var dueDate = new DateOnly(2026, 12, 20);
        var task = new JobTask(Guid.NewGuid(), "Original task", dueDate, memberId);

        Assert.Throws<ArgumentException>(() => task.UpdateDetails("New name", null, Guid.Empty));

        Assert.Equal("Original task", task.Name);
        Assert.Equal(dueDate, task.DueDate);
        Assert.Equal(memberId, task.AssigneeId);
    }
}
