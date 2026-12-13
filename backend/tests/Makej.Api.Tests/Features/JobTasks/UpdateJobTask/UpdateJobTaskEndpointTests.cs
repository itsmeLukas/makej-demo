using System.Net;
using System.Net.Http.Json;
using Makej.Api.Features.JobTasks.UpdateJobTask;
using Makej.Api.Models;
using Makej.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Tests.Features.JobTasks.UpdateJobTask;

public class UpdateJobTaskEndpointTests : IClassFixture<PostgreSqlFixture>, IDisposable
{
    private readonly PostgreSqlFixture _fixture;
    private readonly MakejWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public UpdateJobTaskEndpointTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
        _factory = new MakejWebApplicationFactory(_fixture.ConnectionString);
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task UpdateJobTask_WithValidRequest_ReturnsNoContentAndPreservesCompletedTask()
    {
        // Arrange
        var task = await CreatePersistedTaskAsync(completed: true);
        var request = new UpdateJobTaskRequest(new string('N', 200), new DateOnly(2026, 12, 20));

        // Act
        using var response = await _client.PutAsJsonAsync(
            $"/api/jobs/{task.JobId}/tasks/{task.Id}", request);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        var persistedTask = await verificationContext.JobTasks.SingleAsync(t => t.Id == task.Id);
        Assert.Equal(request.Name, persistedTask.Name);
        Assert.Equal(request.DueDate, persistedTask.DueDate);
        Assert.Equal(task.Id, persistedTask.Id);
        Assert.Equal(task.JobId, persistedTask.JobId);
        Assert.Equal(JobTaskStatus.Completed, persistedTask.Status);
        Assert.Equal(task.CreatedAt, persistedTask.CreatedAt);
    }

    [Fact]
    public async Task UpdateJobTask_WithNullDueDate_ReturnsNoContentAndClearsDueDate()
    {
        // Arrange
        var task = await CreatePersistedTaskAsync();
        var request = new UpdateJobTaskRequest("Updated task", null);

        // Act
        using var response = await _client.PutAsJsonAsync(
            $"/api/jobs/{task.JobId}/tasks/{task.Id}", request);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        var persistedTask = await verificationContext.JobTasks.SingleAsync(t => t.Id == task.Id);
        Assert.Equal(request.Name, persistedTask.Name);
        Assert.Null(persistedTask.DueDate);
        Assert.Equal(task.JobId, persistedTask.JobId);
        Assert.Equal(task.Status, persistedTask.Status);
        Assert.Equal(task.CreatedAt, persistedTask.CreatedAt);
    }

    [Fact]
    public async Task UpdateJobTask_WhenCalledRepeatedly_ReturnsNoContentAndPreservesState()
    {
        // Arrange
        var task = await CreatePersistedTaskAsync();
        var request = new UpdateJobTaskRequest("Updated task", new DateOnly(2026, 12, 21));
        var uri = $"/api/jobs/{task.JobId}/tasks/{task.Id}";

        // Act
        using var firstResponse = await _client.PutAsJsonAsync(uri, request);
        Assert.Equal(HttpStatusCode.NoContent, firstResponse.StatusCode);

        await using var firstVerificationContext = _fixture.CreateDbContext();
        var firstState = await firstVerificationContext.JobTasks.SingleAsync(t => t.Id == task.Id);

        using var retryResponse = await _client.PutAsJsonAsync(uri, request);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, retryResponse.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        var finalState = await verificationContext.JobTasks.SingleAsync(t => t.Id == task.Id);
        Assert.Equal(request.Name, firstState.Name);
        Assert.Equal(request.DueDate, firstState.DueDate);
        AssertSameTask(firstState, finalState);
        Assert.Equal(task.JobId, finalState.JobId);
        Assert.Equal(task.Status, finalState.Status);
        Assert.Equal(task.CreatedAt, finalState.CreatedAt);
        Assert.Equal(1, await verificationContext.JobTasks.CountAsync(t => t.JobId == task.JobId));
    }

    [Theory]
    [InlineData("missing-job")]
    [InlineData("missing-task")]
    [InlineData("wrong-job")]
    public async Task UpdateJobTask_WithInvalidRoute_ReturnsNotFoundAndPreservesOriginalTask(string scenario)
    {
        // Arrange
        var task = await CreatePersistedTaskAsync();
        var jobId = task.JobId;
        var taskId = task.Id;

        await using var dbContext = _fixture.CreateDbContext();
        switch (scenario)
        {
            case "missing-job":
                jobId = Guid.NewGuid();
                break;
            case "missing-task":
                taskId = Guid.NewGuid();
                break;
            case "wrong-job":
                var anotherJob = new Job("Another job");
                dbContext.Jobs.Add(anotherJob);
                await dbContext.SaveChangesAsync();
                jobId = anotherJob.Id;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scenario));
        }

        var originalTaskCount = await dbContext.JobTasks.CountAsync();
        var request = new UpdateJobTaskRequest("Updated task", null);

        // Act
        using var response = await _client.PutAsJsonAsync(
            $"/api/jobs/{jobId}/tasks/{taskId}", request);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        var persistedTask = await verificationContext.JobTasks.SingleAsync(t => t.Id == task.Id);
        AssertSameTask(task, persistedTask);
        Assert.Equal(originalTaskCount, await verificationContext.JobTasks.CountAsync());
    }

    [Theory]
    [InlineData("missing-name")]
    [InlineData("null-name")]
    [InlineData("empty-name")]
    [InlineData("whitespace-name")]
    [InlineData("long-name")]
    [InlineData("invalid-date")]
    public async Task UpdateJobTask_WithInvalidRequest_ReturnsBadRequestAndPreservesOriginalTask(string scenario)
    {
        // Arrange
        var task = await CreatePersistedTaskAsync();
        var request = new Dictionary<string, string?>
        {
            ["name"] = "Updated task",
            ["dueDate"] = "2026-12-20"
        };

        switch (scenario)
        {
            case "missing-name":
                request.Remove("name");
                break;
            case "null-name":
                request["name"] = null;
                break;
            case "empty-name":
                request["name"] = "";
                break;
            case "whitespace-name":
                request["name"] = "   ";
                break;
            case "long-name":
                request["name"] = new string('N', 201);
                break;
            case "invalid-date":
                request["dueDate"] = "2026-02-30";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scenario));
        }

        // Act
        using var response = await _client.PutAsJsonAsync(
            $"/api/jobs/{task.JobId}/tasks/{task.Id}", request);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        var persistedTask = await verificationContext.JobTasks.SingleAsync(t => t.Id == task.Id);
        AssertSameTask(task, persistedTask);
    }

    private async Task<JobTask> CreatePersistedTaskAsync(bool completed = false)
    {
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Test job");
        var task = new JobTask(job.Id, "Original task", new DateOnly(2026, 12, 10));

        if (completed)
            task.Complete();

        dbContext.Jobs.Add(job);
        dbContext.JobTasks.Add(task);
        await dbContext.SaveChangesAsync();

        // PostgreSQL timestamps have microsecond precision.
        await dbContext.Entry(task).ReloadAsync();
        return task;
    }

    private static void AssertSameTask(JobTask expected, JobTask actual)
    {
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.JobId, actual.JobId);
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.DueDate, actual.DueDate);
        Assert.Equal(expected.Status, actual.Status);
        Assert.Equal(expected.CreatedAt, actual.CreatedAt);
    }
}
