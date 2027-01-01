using System.Net;
using System.Net.Http.Json;
using Makej.Api.Features.Jobs.UpdateJob;
using Makej.Api.Models;
using Makej.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Tests.Features.Jobs.UpdateJob;

public class UpdateJobEndpointTests : IClassFixture<PostgreSqlFixture>, IAsyncLifetime
{
    private readonly PostgreSqlFixture _fixture;
    private readonly MakejWebApplicationFactory _factory;
    private HttpClient _client = null!;

    public UpdateJobEndpointTests(PostgreSqlFixture fixture)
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
    public async Task UpdateJob_WithValidRequest_ReturnsNoContentAndPreservesJobAndTasks()
    {
        // Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Original name", "Original description");
        var jobTask = new JobTask(job.Id, "Existing task", new DateOnly(2026, 12, 10));
        jobTask.Complete();

        dbContext.Jobs.Add(job);
        dbContext.JobTasks.Add(jobTask);
        dbContext.Entry(job)
            .Property(j => j.Status)
            .CurrentValue = JobStatus.Completed;
        await dbContext.SaveChangesAsync();
        await dbContext.Entry(job).ReloadAsync();
        await dbContext.Entry(jobTask).ReloadAsync();

        var request = new UpdateJobRequest(new string('N', 100), new string('D', 1000));

        // Act
        using var response = await _client.PutAsJsonAsync($"/api/jobs/{job.Id}", request);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        var persistedJob = await verificationContext.Jobs
            .Include(j => j.JobTasks)
            .SingleAsync(j => j.Id == job.Id);

        Assert.Equal(request.Name, persistedJob.Name);
        Assert.Equal(request.Description, persistedJob.Description);
        Assert.Equal(job.Id, persistedJob.Id);
        Assert.Equal(JobStatus.Completed, persistedJob.Status);
        Assert.Equal(job.CreatedAt, persistedJob.CreatedAt);

        var persistedTask = Assert.Single(persistedJob.JobTasks);
        Assert.Equal(jobTask.Id, persistedTask.Id);
        Assert.Equal(jobTask.JobId, persistedTask.JobId);
        Assert.Equal(jobTask.Name, persistedTask.Name);
        Assert.Equal(jobTask.DueDate, persistedTask.DueDate);
        Assert.Equal(jobTask.Status, persistedTask.Status);
        Assert.Equal(jobTask.CreatedAt, persistedTask.CreatedAt);
    }

    [Fact]
    public async Task UpdateJob_WithNullDescription_ReturnsNoContentAndClearsDescription()
    {
        // Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Original name", "Original description");
        dbContext.Jobs.Add(job);
        await dbContext.SaveChangesAsync();

        var request = new UpdateJobRequest("Updated name", null);

        // Act
        using var response = await _client.PutAsJsonAsync($"/api/jobs/{job.Id}", request);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        var persistedJob = await verificationContext.Jobs.SingleAsync(j => j.Id == job.Id);
        Assert.Equal(request.Name, persistedJob.Name);
        Assert.Null(persistedJob.Description);
    }

    [Fact]
    public async Task UpdateJob_WhenCalledRepeatedly_ReturnsNoContentAndPreservesState()
    {
        // Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Original name", "Original description");
        dbContext.Jobs.Add(job);
        await dbContext.SaveChangesAsync();
        var originalJobCount = await dbContext.Jobs.CountAsync();

        var request = new UpdateJobRequest("Updated name", "Updated description");
        var uri = $"/api/jobs/{job.Id}";

        // Act
        using var firstResponse = await _client.PutAsJsonAsync(uri, request);
        Assert.Equal(HttpStatusCode.NoContent, firstResponse.StatusCode);

        await using var firstVerificationContext = _fixture.CreateDbContext();
        var firstState = await firstVerificationContext.Jobs.SingleAsync(j => j.Id == job.Id);

        using var retryResponse = await _client.PutAsJsonAsync(uri, request);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, retryResponse.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        var finalState = await verificationContext.Jobs.SingleAsync(j => j.Id == job.Id);

        Assert.Equal(request.Name, firstState.Name);
        Assert.Equal(request.Description, firstState.Description);
        Assert.Equal(firstState.Id, finalState.Id);
        Assert.Equal(firstState.Name, finalState.Name);
        Assert.Equal(firstState.Description, finalState.Description);
        Assert.Equal(firstState.Status, finalState.Status);
        Assert.Equal(firstState.CreatedAt, finalState.CreatedAt);
        Assert.Equal(originalJobCount, await verificationContext.Jobs.CountAsync());
    }

    [Fact]
    public async Task UpdateJob_WhenJobDoesNotExist_ReturnsNotFoundAndDoesNotCreateJob()
    {
        // Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Original name", "Original description");
        dbContext.Jobs.Add(job);
        await dbContext.SaveChangesAsync();
        var originalJobCount = await dbContext.Jobs.CountAsync();

        var missingJobId = Guid.NewGuid();
        var request = new UpdateJobRequest("Updated name", "Updated description");

        // Act
        using var response = await _client.PutAsJsonAsync($"/api/jobs/{missingJobId}", request);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        Assert.False(await verificationContext.Jobs.AnyAsync(j => j.Id == missingJobId));
        Assert.Equal(originalJobCount, await verificationContext.Jobs.CountAsync());
        var persistedJob = await verificationContext.Jobs.SingleAsync(j => j.Id == job.Id);
        Assert.Equal(job.Name, persistedJob.Name);
        Assert.Equal(job.Description, persistedJob.Description);
    }

    [Theory]
    [InlineData("missing-name")]
    [InlineData("null-name")]
    [InlineData("empty-name")]
    [InlineData("whitespace-name")]
    [InlineData("long-name")]
    [InlineData("long-description")]
    public async Task UpdateJob_WithInvalidRequest_ReturnsBadRequestAndPreservesOriginalData(string scenario)
    {
        // Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Original name", "Original description");
        dbContext.Jobs.Add(job);
        await dbContext.SaveChangesAsync();
        await dbContext.Entry(job).ReloadAsync();

        // A dictionary allows sending an omitted property as well as an explicit JSON null.
        var request = new Dictionary<string, string?>
        {
            ["name"] = "Updated name",
            ["description"] = "Updated description"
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
                request["name"] = new string('N', 101);
                break;
            case "long-description":
                request["description"] = new string('D', 1001);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scenario));
        }

        // Act
        using var response = await _client.PutAsJsonAsync($"/api/jobs/{job.Id}", request);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        await using var verificationContext = _fixture.CreateDbContext();
        var persistedJob = await verificationContext.Jobs.SingleAsync(j => j.Id == job.Id);

        Assert.Equal(job.Id, persistedJob.Id);
        Assert.Equal(job.Name, persistedJob.Name);
        Assert.Equal(job.Description, persistedJob.Description);
        Assert.Equal(job.Status, persistedJob.Status);
        Assert.Equal(job.CreatedAt, persistedJob.CreatedAt);
    }
}
