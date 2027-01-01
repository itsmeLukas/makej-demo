using System.Net;
using Makej.Api.Models;
using Makej.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Tests.Features.JobTasks.CompleteJobTask;

public class CompleteJobTaskEndpointTests : IClassFixture<PostgreSqlFixture>, IAsyncLifetime
{
    private readonly PostgreSqlFixture _fixture;
    private readonly MakejWebApplicationFactory _factory;
    private HttpClient _client = null!;
    public CompleteJobTaskEndpointTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
        _factory = new MakejWebApplicationFactory(_fixture.ConnectionString);
    }

    public async Task InitializeAsync()
    {
        _client = await TestAuthentication.CreateAuthenticatedClientAsync(_factory);
    }

    public Task DisposeAsync()
    {
        _client?.Dispose();
        _factory.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task CompleteJobTask_WhenTaskExists_ReturnsNoContentAndPersistsCompletedStatus()
    {
        //Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Test job", "Test description");
        var member = new CrewMember("Petr Novák");
        var jobTask = new JobTask(job.Id, "Test Task", new DateOnly(2026, 12, 1), member.Id);
        dbContext.CrewMembers.Add(member);
        dbContext.Jobs.Add(job);
        dbContext.JobTasks.Add(jobTask);
        await dbContext.SaveChangesAsync();
        //Act
        using var response = await _client.PutAsync($"/api/jobs/{job.Id}/tasks/{jobTask.Id}/complete", null);

        //Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        var persistedJobTask = await verificationContext.JobTasks
            .SingleOrDefaultAsync(t => t.Id == jobTask.Id);

        Assert.NotNull(persistedJobTask);
        Assert.Equal(JobTaskStatus.Completed, persistedJobTask.Status);
        Assert.Equal(member.Id, persistedJobTask.AssigneeId);
    }

    [Fact]
    public async Task CompleteJobTask_WhenCalledRepeatedly_ReturnsNoContentAndPreservesTask()
    {
        //Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Test job", "Test description");
        var jobTask = new JobTask(job.Id, "Test Task", new DateOnly(2026, 12, 1));
        dbContext.Jobs.Add(job);
        dbContext.JobTasks.Add(jobTask);
        await dbContext.SaveChangesAsync();
        await dbContext.Entry(jobTask).ReloadAsync();
        //Act
        using var response = await _client.PutAsync($"/api/jobs/{job.Id}/tasks/{jobTask.Id}/complete", null);
        using var retryResponse = await _client.PutAsync($"/api/jobs/{job.Id}/tasks/{jobTask.Id}/complete", null);

        //Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, retryResponse.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        var persistedJobTask = await verificationContext.JobTasks
            .SingleOrDefaultAsync(t => t.JobId == jobTask.JobId);

        Assert.NotNull(persistedJobTask);
        Assert.Equal(jobTask.Id, persistedJobTask.Id);
        Assert.Equal(jobTask.JobId, persistedJobTask.JobId);
        Assert.Equal(jobTask.Name, persistedJobTask.Name);
        Assert.Equal(jobTask.DueDate, persistedJobTask.DueDate);
        Assert.Equal(jobTask.CreatedAt, persistedJobTask.CreatedAt);
        Assert.Equal(JobTaskStatus.Completed, persistedJobTask.Status);
    }

    [Fact]
    public async Task CompleteJobTask_WhenTaskDoesNotExist_ReturnsNotFound()
    {
        //Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Test job", "Test description");
        dbContext.Jobs.Add(job);
        await dbContext.SaveChangesAsync();
        //Act
        using var response = await _client.PutAsync($"/api/jobs/{job.Id}/tasks/{Guid.NewGuid()}/complete", null);

        //Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        var jobTaskExists = await verificationContext.JobTasks.AnyAsync(j => j.JobId == job.Id);

        Assert.False(jobTaskExists);
    }

    [Fact]
    public async Task CompleteJobTask_WhenTaskBelongsToAnotherJob_ReturnsNotFound()
    {
        //Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Test job", "Test description");
        var job2 = new Job("Test job2", "Test description2");
        var jobTask = new JobTask(job.Id, "Test Task", new DateOnly(2026, 12, 1));
        dbContext.Jobs.Add(job);
        dbContext.Jobs.Add(job2);
        dbContext.JobTasks.Add(jobTask);
        await dbContext.SaveChangesAsync();
        //Act
        using var response = await _client.PutAsync($"/api/jobs/{job2.Id}/tasks/{jobTask.Id}/complete", null);

        //Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        var persistedJobTask = await verificationContext.JobTasks
            .SingleOrDefaultAsync(t => t.Id == jobTask.Id);

        Assert.NotNull(persistedJobTask);
        Assert.Equal(JobTaskStatus.Pending, persistedJobTask.Status);
    }

    [Fact]
    public async Task CompleteJobTask_WhenTaskIsCancelled_ReturnsConflictAndPreservesStatus()
    {
        //Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Test job", "Test description");

        var jobTask = new JobTask(job.Id, "Test Task", new DateOnly(2026, 12, 1));
        dbContext.Jobs.Add(job);
        dbContext.JobTasks.Add(jobTask);
        dbContext.Entry(jobTask)
            .Property(t => t.Status)
            .CurrentValue = JobTaskStatus.Cancelled;
        await dbContext.SaveChangesAsync();
        //Act
        using var response = await _client.PutAsync($"/api/jobs/{job.Id}/tasks/{jobTask.Id}/complete", null);

        //Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        var persistedJobTask = await verificationContext.JobTasks
            .SingleOrDefaultAsync(t => t.Id == jobTask.Id);

        Assert.NotNull(persistedJobTask);
        Assert.Equal(JobTaskStatus.Cancelled, persistedJobTask.Status);
    }
}
