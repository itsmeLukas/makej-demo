using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Makej.Api.Data;
using Makej.Api.Features.Jobs.CreateJob;
using Makej.Api.Models;
using Makej.Api.Models.AiProposals;
using Makej.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace Makej.Api.Tests.Features.Jobs.CreateJob;

public class CreateJobEndpointTests : IClassFixture<PostgreSqlFixture>, IAsyncLifetime
{
    private readonly PostgreSqlFixture _fixture;
    private readonly MakejWebApplicationFactory _factory;
    private HttpClient _client = null!;
    public CreateJobEndpointTests(PostgreSqlFixture fixture)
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

        var json = await httpResponse.Content.ReadFromJsonAsync<JsonElement>();
        var status = json.GetProperty("status");
        Assert.Equal(JsonValueKind.String, status.ValueKind);
        Assert.Equal("Active", status.GetString());

        var jobResponse = json.Deserialize<CreateJobResponse>(TestApiJson.Options);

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

    [Fact]
    public void HttpJsonOptions_WhenDeserializingEnums_RejectsNumericAndUnknownValues()
    {
        // Use the real Minimal API configuration, not the test client's options.
        var options = _factory.Services.GetRequiredService<IOptions<HttpJsonOptions>>()
            .Value.SerializerOptions;

        Assert.Equal(JobStatus.Active, JsonSerializer.Deserialize<JobStatus>("\"Active\"", options));
        Assert.Equal(AiActionType.CreateJob, JsonSerializer.Deserialize<AiActionType>("\"CreateJob\"", options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<JobStatus>("0", options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<JobStatus>("\"0\"", options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<JobStatus>("\"UnknownStatus\"", options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AiActionType>("0", options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AiActionType>("\"0\"", options));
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
