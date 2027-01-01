using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Makej.Api.Features.Jobs.GetJobs;
using Makej.Api.Models;
using Makej.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Tests.Features.Jobs.GetJobs;

public class GetJobsEndpointTests : IClassFixture<PostgreSqlFixture>, IAsyncLifetime
{
    private readonly PostgreSqlFixture _fixture;
    private readonly MakejWebApplicationFactory _factory;
    private HttpClient _client = null!;

    public GetJobsEndpointTests(PostgreSqlFixture fixture)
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
    public async Task GetJobs_WhenNoJobsExist_ReturnsEmptyList()
    {
        // Arrange
        await using var dbContext = _fixture.CreateDbContext();
        await dbContext.JobTasks.ExecuteDeleteAsync();
        await dbContext.Jobs.ExecuteDeleteAsync();

        // Act
        using var response = await _client.GetAsync("/api/jobs");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var jobs = await response.Content
            .ReadFromJsonAsync<List<GetJobsResponse>>(TestApiJson.Options);

        Assert.NotNull(jobs);
        Assert.Empty(jobs);
    }

    [Fact]
    public async Task GetJobs_WhenJobsExist_ReturnsJobsOrderedByCreatedAtDescending()
    {
        // Arrange
        await using var dbContext = _fixture.CreateDbContext();
        await dbContext.JobTasks.ExecuteDeleteAsync();
        await dbContext.Jobs.ExecuteDeleteAsync();

        var job1 = new Job("test1", "test d1");
        var job2 = new Job("test2", "test d2");
        var job3 = new Job("test3", "test d3");

        dbContext.Jobs.AddRange(job1, job2, job3);
        dbContext.Entry(job2).Property(j => j.Status).CurrentValue = JobStatus.Completed;
        dbContext.Entry(job3).Property(j => j.Status).CurrentValue = JobStatus.Cancelled;

        var date = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        dbContext.Entry(job1)
            .Property(j => j.CreatedAt)
            .CurrentValue = date.AddDays(-2);

        dbContext.Entry(job2)
            .Property(j => j.CreatedAt)
            .CurrentValue = date;

        dbContext.Entry(job3)
            .Property(j => j.CreatedAt)
            .CurrentValue = date.AddDays(-1);

        await dbContext.SaveChangesAsync();

        // Act
        using var response = await _client.GetAsync("/api/jobs");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(new[] { "Completed", "Cancelled", "Active" },
            json.EnumerateArray().Select(j => j.GetProperty("status").GetString()));

        var jobs = json.Deserialize<List<GetJobsResponse>>(TestApiJson.Options);

        Assert.NotNull(jobs);
        Assert.Equal(3, jobs.Count);

        Assert.Equal(job2.Id, jobs[0].Id);
        Assert.Equal(job3.Id, jobs[1].Id);
        Assert.Equal(job1.Id, jobs[2].Id);

        Assert.Equal(job2.Name, jobs[0].Name);
        Assert.Equal(job2.Description, jobs[0].Description);
        Assert.Equal(job2.Status, jobs[0].Status);
        Assert.Equal(date, jobs[0].CreatedAt);
    }
}