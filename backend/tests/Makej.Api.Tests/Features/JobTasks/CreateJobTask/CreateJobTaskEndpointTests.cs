using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Makej.Api.Features.JobTasks.CreateJobTask;
using Makej.Api.Models;
using Makej.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Tests.Features.JobTasks.CreateJobTask;

public class CreateJobTaskEndpointTests : IClassFixture<PostgreSqlFixture>, IAsyncLifetime
{
    private readonly PostgreSqlFixture _fixture;
    private readonly MakejWebApplicationFactory _factory;
    private HttpClient _client = null!;
    public CreateJobTaskEndpointTests(PostgreSqlFixture fixture)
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
                    dueDate, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            null);

        dbContext.Jobs.Add(job);
        await dbContext.SaveChangesAsync();

        // Act
        using var response = await _client.PostAsJsonAsync(
            $"/api/jobs/{job.Id}/tasks", dueDate is null
                ? (object)new { request.Name, request.DueDate }
                : request);

        // Assert HTTP response
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Pending", json.GetProperty("status").GetString());

        var jobTaskResponse = json.Deserialize<CreateJobTaskResponse>(TestApiJson.Options);

        Assert.NotNull(jobTaskResponse);
        Assert.NotEqual(Guid.Empty, jobTaskResponse.Id);
        Assert.Equal(job.Id, jobTaskResponse.JobId);
        Assert.Equal(request.Name, jobTaskResponse.Name);
        Assert.Equal(request.DueDate, jobTaskResponse.DueDate);
        Assert.Equal(JobTaskStatus.Pending, jobTaskResponse.Status);
        Assert.Null(jobTaskResponse.AssigneeId);

        // Assert persistence
        await using var verificationContext = _fixture.CreateDbContext();

        var persistedJobTask = await verificationContext.JobTasks
            .SingleOrDefaultAsync(t => t.Id == jobTaskResponse.Id);

        Assert.NotNull(persistedJobTask);
        Assert.Equal(job.Id, persistedJobTask.JobId);
        Assert.Equal(request.Name, persistedJobTask.Name);
        Assert.Equal(request.DueDate, persistedJobTask.DueDate);
        Assert.Equal(JobTaskStatus.Pending, persistedJobTask.Status);
        Assert.Null(persistedJobTask.AssigneeId);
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
        var request = new CreateJobTaskRequest(name!, null, null);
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
        var request = new CreateJobTaskRequest("Test", null, null);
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

        var request = new CreateJobTaskRequest(new string('N', 200), null, null);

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

        var request = new CreateJobTaskRequest(new string('N', 201), null, null);

        // Act
        using var response = await _client.PostAsJsonAsync($"/api/jobs/{job.Id}/tasks", request);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        Assert.False(await verificationContext.JobTasks.AnyAsync(t => t.JobId == job.Id));
    }

    [Fact]
    public async Task CreateJobTask_WithExistingAssignee_ReturnsCreatedAndPersistsAssignment()
    {
        await using var db = _fixture.CreateDbContext();
        var job = new Job("Assigned job");
        var member = new CrewMember("Petr Novák", "Peťa");
        db.Jobs.Add(job);
        db.CrewMembers.Add(member);
        await db.SaveChangesAsync();

        using var response = await _client.PostAsJsonAsync($"/api/jobs/{job.Id}/tasks",
            new CreateJobTaskRequest("Assigned task", null, member.Id));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<CreateJobTaskResponse>(TestApiJson.Options);
        Assert.NotNull(body);
        Assert.Equal(member.Id, body.AssigneeId);

        await using var verification = _fixture.CreateDbContext();
        var persisted = await verification.JobTasks.SingleAsync(t => t.Id == body.Id);
        Assert.Equal(member.Id, persisted.AssigneeId);
        Assert.Equal(job.Id, persisted.JobId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreateJobTask_WithInvalidAssignee_ReturnsBadRequestWithoutPersistence(bool empty)
    {
        await using var db = _fixture.CreateDbContext();
        var job = new Job("Assignment validation job");
        db.Jobs.Add(job);
        await db.SaveChangesAsync();

        var assigneeId = empty ? Guid.Empty : Guid.NewGuid();
        using var response = await _client.PostAsJsonAsync($"/api/jobs/{job.Id}/tasks",
            new CreateJobTaskRequest("Invalid assignment", null, assigneeId));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(await db.JobTasks.AnyAsync(t => t.JobId == job.Id));
    }
}
