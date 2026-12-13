using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Makej.Api.Features.JobTasks.CreateJobTask;
using Makej.Api.Models;
using Makej.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Tests.Features.JobTasks.CreateJobTask;

public class CreateJobTaskEndpointTests : IClassFixture<PostgreSqlFixture>, IDisposable
{
    private readonly PostgreSqlFixture _fixture;
    private readonly MakejWebApplicationFactory _factory;
    private readonly HttpClient _client;
    public CreateJobTaskEndpointTests(PostgreSqlFixture fixture)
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

    [Theory]
    [InlineData("2026-12-10")]
    [InlineData(null)]
    public async Task CreateJobTask_WithValidRequest_ReturnsCreatedAndPersistsJobTask(
    string? dueDate)
    {
        // Arrange
        await using var dbContext = _fixture.CreateDbContext();

        var job = new Job("Test job");

        var request = new CreateJobTaskRequest(
            "Test task",
            dueDate == null
                ? null
                : DateOnly.ParseExact(
                    dueDate, "yyyy-MM-dd", CultureInfo.InvariantCulture));

        dbContext.Jobs.Add(job);
        await dbContext.SaveChangesAsync();

        // Act
        using var response = await _client.PostAsJsonAsync(
            $"/api/jobs/{job.Id}/tasks", request);

        // Assert HTTP response
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var jobTaskResponse = await response.Content
            .ReadFromJsonAsync<CreateJobTaskResponse>();

        Assert.NotNull(jobTaskResponse);
        Assert.NotEqual(Guid.Empty, jobTaskResponse.Id);
        Assert.Equal(job.Id, jobTaskResponse.JobId);
        Assert.Equal(request.Name, jobTaskResponse.Name);
        Assert.Equal(request.DueDate, jobTaskResponse.DueDate);
        Assert.Equal(JobTaskStatus.Pending, jobTaskResponse.Status);

        // Assert persistence
        await using var verificationContext = _fixture.CreateDbContext();

        var persistedJobTask = await verificationContext.JobTasks
            .SingleOrDefaultAsync(t => t.Id == jobTaskResponse.Id);

        Assert.NotNull(persistedJobTask);
        Assert.Equal(job.Id, persistedJobTask.JobId);
        Assert.Equal(request.Name, persistedJobTask.Name);
        Assert.Equal(request.DueDate, persistedJobTask.DueDate);
        Assert.Equal(JobTaskStatus.Pending, persistedJobTask.Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateJobTask_WithInvalidName_ReturnsBadRequestAndDoesNotPersistTask(string? name)
    {
        // Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Test job");
        dbContext.Jobs.Add(job);
        await dbContext.SaveChangesAsync();
        //Act
        var request = new CreateJobTaskRequest(name!, null);
        using var response = await _client.PostAsJsonAsync($"/api/jobs/{job.Id}/tasks", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        Assert.False(await dbContext.JobTasks
            .AnyAsync(j => j.JobId == job.Id));
    }

    [Fact]
    public async Task CreateJobTask_WithInvalidDueDate_ReturnsBadRequestAndDoesNotPersistTask()
    {
        // Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Test job");
        dbContext.Jobs.Add(job);
        await dbContext.SaveChangesAsync();
        var request = new
        {
            Name = "Test task",
            DueDate = "2026-02-30"
        };
        //Act
        using var response = await _client.PostAsJsonAsync($"/api/jobs/{job.Id}/tasks", request);
        //Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(await dbContext.JobTasks
            .AnyAsync(j => j.JobId == job.Id));
    }

    [Fact]
    public async Task CreateJobTask_WhenJobDoesNotExist_ReturnsNotFoundAndDoesNotPersistTask()
    {
        //Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var jobTasksCount = await dbContext.JobTasks.CountAsync();
        var jobId = Guid.NewGuid();
        var request = new CreateJobTaskRequest("Test", null);
        //Act
        using var response = await _client.PostAsJsonAsync($"/api/jobs/{jobId}/tasks", request);
        //Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(jobTasksCount, await dbContext.JobTasks.CountAsync());
    }

    [Fact]
    public async Task CreateJobTask_WithNameOf200Characters_ReturnsCreatedAndPersistsTask()
    {
        // Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Test job");
        dbContext.Jobs.Add(job);
        await dbContext.SaveChangesAsync();

        var request = new CreateJobTaskRequest(new string('N', 200), null);

        // Act
        using var response = await _client.PostAsJsonAsync($"/api/jobs/{job.Id}/tasks", request);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        var persistedTask = await verificationContext.JobTasks.SingleAsync(t => t.JobId == job.Id);
        Assert.Equal(request.Name, persistedTask.Name);
    }

    [Fact]
    public async Task CreateJobTask_WithNameOf201Characters_ReturnsBadRequestAndDoesNotPersistTask()
    {
        // Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Test job");
        dbContext.Jobs.Add(job);
        await dbContext.SaveChangesAsync();

        var request = new CreateJobTaskRequest(new string('N', 201), null);

        // Act
        using var response = await _client.PostAsJsonAsync($"/api/jobs/{job.Id}/tasks", request);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        Assert.False(await verificationContext.JobTasks.AnyAsync(t => t.JobId == job.Id));
    }
}
