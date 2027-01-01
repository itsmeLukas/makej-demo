using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Runtime.CompilerServices;
using Makej.Api.Features.Jobs.GetJob;
using Makej.Api.Models;
using Makej.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Tests.Features.Jobs.GetJob;

public class GetJobEndpointTests : IClassFixture<PostgreSqlFixture>, IAsyncLifetime
{
    private readonly PostgreSqlFixture _fixture;
    private readonly MakejWebApplicationFactory _factory;
    private HttpClient _client = null!;

    public GetJobEndpointTests(PostgreSqlFixture fixture)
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
    public async Task GetJob_WhenJobDoesNotExist_ReturnsNotFound()
    {
        // Arrange
        var id = Guid.NewGuid();

        // Act
        using var response = await _client.GetAsync($"/api/jobs/{id}");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetJob_WhenJobExists_ReturnsJobWithTasks()
    {
        // Arrange
        var job = new Job("test job", "test description");
        var member = new CrewMember("Petr Novák");
        var jobTask = new JobTask(job.Id, "jobTask1", new DateOnly(2026, 1, 1), member.Id);
        var jobTask2 = new JobTask(job.Id, "jobTask2");
        var laterTask = new JobTask(job.Id, "Later task");

        await using var dbContext = _fixture.CreateDbContext();

        dbContext.Jobs.Add(job);
        dbContext.CrewMembers.Add(member);
        dbContext.JobTasks.AddRange(laterTask, jobTask, jobTask2);
        var createdAt = new DateTime(2026, 12, 22, 8, 0, 0, DateTimeKind.Utc);
        dbContext.Entry(jobTask).Property(t => t.CreatedAt).CurrentValue = createdAt;
        dbContext.Entry(jobTask2).Property(t => t.CreatedAt).CurrentValue = createdAt;
        dbContext.Entry(laterTask).Property(t => t.CreatedAt).CurrentValue = createdAt.AddDays(1);

        dbContext.Entry(jobTask2).Property(t => t.Status).CurrentValue = JobTaskStatus.Completed;
        dbContext.Entry(laterTask).Property(t => t.Status).CurrentValue = JobTaskStatus.Cancelled;

        await dbContext.SaveChangesAsync();

        // Act
        using var response = await _client.GetAsync($"/api/jobs/{job.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Active", json.GetProperty("status").GetString());
        var rawTasks = json.GetProperty("jobTasks").EnumerateArray().ToArray();
        Assert.Equal("Pending", rawTasks.Single(t => t.GetProperty("id").GetGuid() == jobTask.Id)
            .GetProperty("status").GetString());
        Assert.Equal("Completed", rawTasks.Single(t => t.GetProperty("id").GetGuid() == jobTask2.Id)
            .GetProperty("status").GetString());
        Assert.Equal("Cancelled", rawTasks.Single(t => t.GetProperty("id").GetGuid() == laterTask.Id)
            .GetProperty("status").GetString());

        var returnedJob = json.Deserialize<GetJobResponse>(TestApiJson.Options);

        Assert.NotNull(returnedJob);
        Assert.Equal(job.Id, returnedJob.Id);
        Assert.Equal(job.Name, returnedJob.Name);
        Assert.Equal(3, returnedJob.JobTasks.Count);
        Assert.Equal(new[] { laterTask, jobTask, jobTask2 }.OrderBy(t => t.CreatedAt).ThenBy(t => t.Id).Select(t => t.Id),
            returnedJob.JobTasks.Select(t => t.Id));

        var returnedJobTask = returnedJob.JobTasks
            .Single(t => t.Id == jobTask.Id);

        var returnedJobTask2 = returnedJob.JobTasks
            .Single(t => t.Id == jobTask2.Id);

        Assert.Equal(jobTask.Name, returnedJobTask.Name);
        Assert.Equal(jobTask.DueDate, returnedJobTask.DueDate);
        Assert.Equal(member.Id, returnedJobTask.AssigneeId);

        Assert.Equal(jobTask2.Name, returnedJobTask2.Name);
        Assert.Null(returnedJobTask2.DueDate);
        Assert.Null(returnedJobTask2.AssigneeId);
    }
}
