using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using Makej.Api.Features.Jobs.GetJob;
using Makej.Api.Models;
using Makej.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Tests.Features.Jobs.GetJob;

public class GetJobEndpointTests : IClassFixture<PostgreSqlFixture>, IDisposable
{
    private readonly PostgreSqlFixture _fixture;
    private readonly MakejWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public GetJobEndpointTests(PostgreSqlFixture fixture)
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
        var jobTask = new JobTask(job.Id, "jobTask1", new DateOnly(2026, 1, 1));
        var jobTask2 = new JobTask(job.Id, "jobTask2");

        await using var dbContext = _fixture.CreateDbContext();

        dbContext.Jobs.Add(job);
        dbContext.JobTasks.AddRange(jobTask, jobTask2);

        await dbContext.SaveChangesAsync();

        // Act
        using var response = await _client.GetAsync($"/api/jobs/{job.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var returnedJob = await response.Content
            .ReadFromJsonAsync<GetJobResponse>();

        Assert.NotNull(returnedJob);
        Assert.Equal(job.Id, returnedJob.Id);
        Assert.Equal(job.Name, returnedJob.Name);
        Assert.Equal(2, returnedJob.JobTasks.Count);

        var returnedJobTask = returnedJob.JobTasks
            .Single(t => t.Id == jobTask.Id);

        var returnedJobTask2 = returnedJob.JobTasks
            .Single(t => t.Id == jobTask2.Id);

        Assert.Equal(jobTask.Name, returnedJobTask.Name);
        Assert.Equal(jobTask.DueDate, returnedJobTask.DueDate);

        Assert.Equal(jobTask2.Name, returnedJobTask2.Name);
        Assert.Null(returnedJobTask2.DueDate);
    }
}
