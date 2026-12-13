using System.Net;
using System.Net.Http.Json;
using Makej.Api.Data;
using Makej.Api.Features.Jobs.CreateJob;
using Makej.Api.Models;
using Makej.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Makej.Api.Tests.Features.Jobs.CreateJob;

public class CreateJobEndpointTests : IClassFixture<PostgreSqlFixture>, IDisposable
{
    private readonly PostgreSqlFixture _fixture;
    private readonly MakejWebApplicationFactory _factory;
    private readonly HttpClient _client;
    public CreateJobEndpointTests(PostgreSqlFixture fixture)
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
    public void Application_WhenStarted_UsesTestDatabase()
    {

        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MakejDbContext>();
        var connectionString = dbContext.Database.GetConnectionString();
        Assert.Equal(_fixture.ConnectionString, connectionString);
    }

    [Fact]
    public async Task CreateJob_WithValidRequest_ReturnsCreatedAndPersistsJob()
    {
        // Arrange
        var jobRequest = new CreateJobRequest(
            "Test job", "Test description");

        // Act
        using var httpResponse = await _client.PostAsJsonAsync(
            "/api/jobs", jobRequest);

        // Assert
        Assert.Equal(HttpStatusCode.Created, httpResponse.StatusCode);

        var jobResponse = await httpResponse.Content
            .ReadFromJsonAsync<CreateJobResponse>();

        Assert.NotNull(jobResponse);
        Assert.Equal(jobRequest.Name, jobResponse.Name);
        Assert.Equal(jobRequest.Description, jobResponse.Description);
        Assert.Equal(JobStatus.Active, jobResponse.Status);
        Assert.NotEqual(Guid.Empty, jobResponse.Id);
        Assert.Equal($"/api/jobs/{jobResponse.Id}",
            httpResponse.Headers.Location?.OriginalString);

        // Assert persistence
        await using var dbContext = _fixture.CreateDbContext();

        var jobPersisted = await dbContext.Jobs
            .SingleOrDefaultAsync(job => job.Id == jobResponse.Id);

        Assert.NotNull(jobPersisted);
        Assert.Equal(jobResponse.Name, jobPersisted.Name);
        Assert.Equal(jobResponse.Description, jobPersisted.Description);
        Assert.Equal(jobResponse.Status, jobPersisted.Status);
        Assert.Equal(jobResponse.Id, jobPersisted.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateJob_WithInvalidName_ReturnsBadRequestAndDoesNotPersistJob(string? name)
    {
        // Arrange
        var jobRequest = new CreateJobRequest(name!, "Test description");
        await using var dbContext = _fixture.CreateDbContext();
        var persistedJobsCount = await dbContext.Jobs.CountAsync();

        // Act
        using var httpResponse = await _client.PostAsJsonAsync(
            "/api/jobs", jobRequest);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, httpResponse.StatusCode);
        var currentJobsCount = await dbContext.Jobs.CountAsync();
        Assert.Equal(persistedJobsCount, currentJobsCount);
    }

    [Theory]
    [InlineData(101, 100)]
    [InlineData(100, 1001)]
    public async Task CreateJob_WithExceededMaxLength_ReturnsBadRequestAndDoesNotPersistJob(
    int nameLength,
    int descriptionLength)
    {
        // Arrange
        var jobRequest = new CreateJobRequest(
            new string('A', nameLength),
            new string('B', descriptionLength)
        );

        await using var dbContext = _fixture.CreateDbContext();
        var persistedJobsCount = await dbContext.Jobs.CountAsync();

        // Act
        using var httpResponse = await _client.PostAsJsonAsync(
            "/api/jobs", jobRequest);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, httpResponse.StatusCode);

        var currentJobsCount = await dbContext.Jobs.CountAsync();
        Assert.Equal(persistedJobsCount, currentJobsCount);
    }

}
