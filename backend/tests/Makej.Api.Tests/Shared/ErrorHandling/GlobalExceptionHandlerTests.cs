using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Makej.Api.Data;
using Makej.Api.Features.Jobs.CreateJob;
using Makej.Api.Features.JobTasks.CreateJobTask;
using Makej.Api.Models;
using Makej.Api.Shared.ErrorHandling;
using Makej.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Makej.Api.Tests.Shared.ErrorHandling;

public class GlobalExceptionHandlerTests : IClassFixture<PostgreSqlFixture>, IDisposable
{
    private const string SensitiveMarker = "synthetic-internal-error-marker";
    private readonly PostgreSqlFixture _fixture;
    private readonly MakejWebApplicationFactory _factory;

    public GlobalExceptionHandlerTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
        _factory = new MakejWebApplicationFactory(fixture.ConnectionString);
    }

    public void Dispose() => _factory.Dispose();

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task GetJobs_WhenUnexpectedExceptionOccurs_ReturnsSafeInternalServerError(string environment)
    {
        // Arrange
        using var client = await CreateClientAsync(environment, new InvalidOperationException(SensitiveMarker));

        // Act
        using var response = await client.GetAsync("/api/jobs");

        // Assert
        var problem = await AssertProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.Equal("An unexpected error occurred.", problem.GetProperty("detail").GetString());
        Assert.False(problem.TryGetProperty("errors", out _));
    }

    [Fact]
    public async Task CreateJob_WhenSaved_LogsCreatedJobIdWithoutRequestData()
    {
        // Arrange
        var logs = new TestLogProvider();
        using var client = await CreateClientAsync("Production", accept: "application/json", logProvider: logs);

        // Act
        using var response = await client.PostAsJsonAsync("/api/jobs",
            new { name = SensitiveMarker, description = "synthetic-private-description" });

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var job = await response.Content.ReadFromJsonAsync<JsonElement>();
        var entry = Assert.Single(logs.Entries, IsJobCreated);
        Assert.Equal(job.GetProperty("id").GetGuid(), Assert.IsType<Guid>(entry.Fields["JobId"]));
        Assert.Null(entry.Exception);
        AssertNoDisclosure(logs, SensitiveMarker);
        AssertNoDisclosure(logs, "synthetic-private-description");
    }

    [Fact]
    public async Task CreateJobTask_WhenSaved_LogsCreatedTaskAndJobIdsWithoutRequestData()
    {
        // Arrange
        var logs = new TestLogProvider();
        using var client = await CreateClientAsync("Production", accept: "application/json", logProvider: logs);
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Test job");
        dbContext.Jobs.Add(job);
        await dbContext.SaveChangesAsync();

        // Act
        using var response = await client.PostAsJsonAsync($"/api/jobs/{job.Id}/tasks",
            new { name = SensitiveMarker, dueDate = (string?)null });

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var task = await response.Content.ReadFromJsonAsync<JsonElement>();
        var taskId = task.GetProperty("id").GetGuid();
        var entry = Assert.Single(logs.Entries, IsJobTaskCreated);
        Assert.Equal(taskId, Assert.IsType<Guid>(entry.Fields["JobTaskId"]));
        Assert.Equal(job.Id, Assert.IsType<Guid>(entry.Fields["JobId"]));
        Assert.Null(entry.Exception);
        Assert.True(await dbContext.JobTasks.AnyAsync(t => t.Id == taskId && t.JobId == job.Id));
        AssertNoDisclosure(logs, SensitiveMarker);
    }

    [Fact]
    public async Task CreateJobTask_WhenDatabaseRejectsForeignKey_LogsSafeCorrelatedErrorWithoutSuccess()
    {
        // Arrange: the endpoint's existence check passes; PostgreSQL rejects the changed FK on INSERT.
        var logs = new TestLogProvider();
        var missingJobId = Guid.NewGuid();
        var interceptor = new InvalidJobTaskForeignKeyInterceptor(missingJobId);
        using var client = await CreateClientAsync("Production", logProvider: logs, saveInterceptor: interceptor);
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Test job");
        dbContext.Jobs.Add(job);
        await dbContext.SaveChangesAsync();
        Assert.False(await dbContext.Jobs.AnyAsync(j => j.Id == missingJobId));

        // Act
        using var response = await client.PostAsJsonAsync($"/api/jobs/{job.Id}/tasks",
            new { name = SensitiveMarker, dueDate = (string?)null });

        // Assert: verify a genuine database constraint violation, not just any HTTP 500.
        var problem = await AssertProblemAsync(response, HttpStatusCode.InternalServerError);
        var failure = Assert.IsType<DbUpdateException>(interceptor.Failure);
        var postgres = Assert.IsType<PostgresException>(failure.InnerException);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, postgres.SqlState);
        Assert.DoesNotContain(logs.Entries, IsJobTaskCreated);
        Assert.False(await dbContext.JobTasks.AnyAsync(t => t.JobId == job.Id || t.JobId == missingJobId));
        var error = Assert.Single(logs.Entries, IsRequestError);
        Assert.Equal(typeof(GlobalExceptionHandler).FullName, error.Category);
        Assert.Equal(LogLevel.Error, error.Level);
        Assert.Equal(problem.GetProperty("traceId").GetString(), Assert.IsType<string>(error.Fields["TraceId"]));
        Assert.Equal(typeof(DbUpdateException).FullName, Assert.IsType<string>(error.Fields["ExceptionType"]));
        Assert.Null(error.Exception);
        Assert.DoesNotContain(missingJobId.ToString(), await response.Content.ReadAsStringAsync());
        AssertNoDisclosure(logs, SensitiveMarker);
        AssertNoDisclosure(logs, missingJobId.ToString());
    }

    [Fact]
    public async Task CreateJob_WhenSaveFails_DoesNotLogSuccess()
    {
        // Arrange: fail inside SaveChangesAsync, after the entity has an ID.
        var logs = new TestLogProvider();
        using var client = await CreateClientAsync("Production", logProvider: logs, failSave: true);

        // Act
        using var response = await client.PostAsJsonAsync("/api/jobs", new { name = "Test job" });

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.DoesNotContain(logs.Entries, IsJobCreated);
        Assert.Single(logs.Entries, IsRequestError);
        AssertNoDisclosure(logs, SensitiveMarker);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task GetJobs_WhenUnexpectedExceptionOccurs_LogsOneSafeCorrelatedError(string environment)
    {
        // Arrange
        var exception = new InvalidOperationException(SensitiveMarker);
        var logs = new TestLogProvider();
        using var client = await CreateClientAsync(environment, exception, logProvider: logs);

        // Act
        using var response = await client.GetAsync("/api/jobs");

        // Assert
        var problem = await AssertProblemAsync(response, HttpStatusCode.InternalServerError);
        var error = Assert.Single(logs.Entries, IsRequestError);
        Assert.Equal(typeof(GlobalExceptionHandler).FullName, error.Category);
        Assert.Equal(LogLevel.Error, error.Level);
        Assert.Equal(problem.GetProperty("traceId").GetString(), Assert.IsType<string>(error.Fields["TraceId"]));
        Assert.Equal(typeof(InvalidOperationException).FullName, Assert.IsType<string>(error.Fields["ExceptionType"]));
        Assert.Null(error.Exception);
        AssertNoDisclosure(logs, SensitiveMarker);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("text/html")]
    public async Task GetJobs_WhenAcceptVaries_ReturnsSafeInternalServerError(string? accept)
    {
        // Arrange: Development is intentionally used to detect accidental exception disclosure.
        var logs = new TestLogProvider();
        using var client = await CreateClientAsync("Development", new InvalidOperationException(SensitiveMarker), accept, logs);

        // Act
        using var response = await client.GetAsync("/api/jobs");

        // Assert
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Single(logs.Entries, IsRequestError);
        AssertNoDisclosure(logs, SensitiveMarker);
        if (accept is null)
        {
            await AssertProblemAsync(response, HttpStatusCode.InternalServerError);
        }
        else
        {
            // Unsupported media types need not return ProblemDetails, but must not disclose internals.
            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain(SensitiveMarker, body);
            Assert.DoesNotContain("System.InvalidOperationException", body);
            Assert.DoesNotContain("Makej.Api.Features", body);
            Assert.DoesNotContain("stackTrace", body, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData(400)]
    [InlineData(413)]
    public async Task GetJobs_WhenInterceptorThrowsBadHttpRequestException_HandlerPreservesStatusCode(int statusCode)
    {
        // Arrange: synthetic status preservation, not a Kestrel request-body size test.
        var logs = new TestLogProvider();
        using var client = await CreateClientAsync("Production", new BadHttpRequestException(SensitiveMarker, statusCode), logProvider: logs);

        // Act
        using var response = await client.GetAsync("/api/jobs");

        // Assert
        var problem = await AssertProblemAsync(response, (HttpStatusCode)statusCode);
        Assert.Equal("The request could not be processed.", problem.GetProperty("detail").GetString());
        Assert.DoesNotContain(logs.Entries, IsRequestError);
        Assert.NotEqual("Internal Server Error", problem.GetProperty("title").GetString());
    }

    [Theory]
    [InlineData("Development", "{\"name\":\"Task\",\"dueDate\":\"2026-02-30\"}")]
    [InlineData("Production", "{\"name\":\"Task\",\"dueDate\":\"2026-02-30\"}")]
    [InlineData("Production", "{\"name\":")]
    public async Task CreateJobTask_WithInvalidJson_ReturnsSafeBadRequest(string environment, string json)
    {
        // Arrange
        using var client = await CreateClientAsync(environment);
        var job = new Job("Test job");
        await using var dbContext = _fixture.CreateDbContext();
        dbContext.Jobs.Add(job);
        await dbContext.SaveChangesAsync();
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        // Act
        using var response = await client.PostAsync($"/api/jobs/{job.Id}/tasks", content);

        // Assert
        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal("Bad Request", problem.GetProperty("title").GetString());
        Assert.False(problem.TryGetProperty("errors", out _));
        Assert.False(await dbContext.JobTasks.AnyAsync(t => t.JobId == job.Id));
    }

    [Fact]
    public async Task CreateJobTask_WithEmptyName_ReturnsValidationProblemDetails()
    {
        // Arrange
        using var client = await CreateClientAsync("Production");
        var job = new Job("Test job");
        await using var dbContext = _fixture.CreateDbContext();
        dbContext.Jobs.Add(job);
        await dbContext.SaveChangesAsync();

        // Act
        using var response = await client.PostAsJsonAsync(
            $"/api/jobs/{job.Id}/tasks", new { name = "", dueDate = (string?)null });

        // Assert
        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("Name", out var nameErrors));
        Assert.True(nameErrors.GetArrayLength() > 0);
        Assert.False(await dbContext.JobTasks.AnyAsync(t => t.JobId == job.Id));
    }

    [Fact]
    public async Task GetJob_WhenJobDoesNotExist_ReturnsNotFoundProblemDetails()
    {
        // Arrange
        var logs = new TestLogProvider();
        using var client = await CreateClientAsync("Production", logProvider: logs);

        // Act
        using var response = await client.GetAsync($"/api/jobs/{Guid.NewGuid()}");

        // Assert
        var problem = await AssertProblemAsync(response, HttpStatusCode.NotFound);
        Assert.DoesNotContain(logs.Entries, IsRequestError);
        Assert.Equal("Not Found", problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task CompleteJobTask_WhenCancelled_ReturnsConflictProblemDetails()
    {
        // Arrange
        using var client = await CreateClientAsync("Production");
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Test job");
        var task = new JobTask(job.Id, "Cancelled task");
        dbContext.Jobs.Add(job);
        dbContext.JobTasks.Add(task);
        dbContext.Entry(task).Property(t => t.Status).CurrentValue = JobTaskStatus.Cancelled;
        await dbContext.SaveChangesAsync();

        // Act
        using var response = await client.PutAsync($"/api/jobs/{job.Id}/tasks/{task.Id}/complete", null);

        // Assert
        var problem = await AssertProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Equal("Conflict", problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task UpdateJobTask_WithValidRequest_ReturnsNoContentWithoutProblemDetails()
    {
        // Arrange
        using var client = await CreateClientAsync("Production");
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Test job");
        var task = new JobTask(job.Id, "Original task");
        dbContext.Jobs.Add(job);
        dbContext.JobTasks.Add(task);
        await dbContext.SaveChangesAsync();

        // Act
        using var response = await client.PutAsJsonAsync(
            $"/api/jobs/{job.Id}/tasks/{task.Id}", new { name = "Updated task", dueDate = (string?)null });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
    }

    private async Task<HttpClient> CreateClientAsync(
        string environment,
        Exception? exception = null,
        string? accept = "application/problem+json",
        ILoggerProvider? logProvider = null,
        bool failSave = false,
        SaveChangesInterceptor? saveInterceptor = null)
    {
        // Keep the existing isolated PostgreSQL configuration; inject faults only into this test host.
        var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            if (logProvider is not null)
            {
                builder.ConfigureLogging(logging => logging.AddProvider(logProvider));
            }
            if (failSave)
            {
                builder.ConfigureTestServices(services =>
                    services.ConfigureDbContext<MakejDbContext>(options =>
                        options.AddInterceptors(new ThrowingSaveInterceptor())));
            }
            if (saveInterceptor is not null)
            {
                builder.ConfigureTestServices(services =>
                    services.ConfigureDbContext<MakejDbContext>(options =>
                        options.AddInterceptors(saveInterceptor)));
            }
            if (exception is not null)
            {
                builder.ConfigureTestServices(services =>
                    services.ConfigureDbContext<MakejDbContext>(options =>
                        options.AddInterceptors(new ThrowingCommandInterceptor(exception))));
            }
        });

        var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);
        if (accept is not null)
        {
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        }
        return client;
    }

    private static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expectedStatus)
    {
        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var body = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(body);
        var problem = document.RootElement;

        Assert.Equal((int)expectedStatus, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("title").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("type").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
        Assert.False(problem.TryGetProperty("exception", out _));
        Assert.False(problem.TryGetProperty("stackTrace", out _));
        Assert.DoesNotContain(SensitiveMarker, body);
        Assert.DoesNotContain("System.InvalidOperationException", body);
        Assert.DoesNotContain("BadHttpRequestException", body);
        Assert.DoesNotContain("System.Text.Json.JsonException", body);
        Assert.DoesNotContain("Makej.Api.Features", body);

        return problem.Clone();
    }

    private static bool IsJobCreated(LogEntry entry) =>
        entry.Category == typeof(CreateJobRequest).FullName
        && entry.Level == LogLevel.Information && entry.Fields.ContainsKey("JobId");

    private static bool IsJobTaskCreated(LogEntry entry) =>
        entry.Category == typeof(CreateJobTaskRequest).FullName
        && entry.Level == LogLevel.Information
        && entry.Fields.ContainsKey("JobTaskId") && entry.Fields.ContainsKey("JobId");

    // EF may report a separate database failure. Count request errors only, but check all logs for leaks.
    private static bool IsRequestError(LogEntry entry) =>
        entry.Level >= LogLevel.Error &&
        (entry.Category.StartsWith("Makej.Api.", StringComparison.Ordinal)
         || entry.Category == "Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware");

    private static void AssertNoDisclosure(TestLogProvider logs, string marker)
    {
        foreach (var entry in logs.Entries)
        {
            // Report the emitting category and EventId, not the potentially sensitive contents.
            var source = $"{entry.Category}, EventId {entry.EventId.Id} ({entry.EventId.Name})";
            Assert.False(entry.Message.Contains(marker, StringComparison.Ordinal),
                $"Sensitive marker in log message: {source}");
            Assert.False(entry.Exception?.ToString().Contains(marker, StringComparison.Ordinal) == true,
                $"Sensitive marker in logged exception: {source}");
            Assert.False(entry.Fields.Values.Any(value => value?.ToString()?.Contains(marker, StringComparison.Ordinal) == true),
                $"Sensitive marker in structured log fields: {source}");
        }
    }

    private sealed record LogEntry(string Category, LogLevel Level, EventId EventId, string Message,
        IReadOnlyDictionary<string, object?> Fields, Exception? Exception);

    private sealed class TestLogProvider : ILoggerProvider
    {
        public ConcurrentQueue<LogEntry> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new TestLogger(categoryName, Entries);

        public void Dispose() { }

        private sealed class TestLogger(string category, ConcurrentQueue<LogEntry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                var fields = new Dictionary<string, object?>();
                if (state is IEnumerable<KeyValuePair<string, object?>> properties)
                {
                    foreach (var property in properties)
                    {
                        fields[property.Key] = property.Value;
                    }
                }
                entries.Enqueue(new LogEntry(category, logLevel, eventId, formatter(state, exception), fields, exception));
            }
        }
    }

    // Modify only this test host's pending entity; let PostgreSQL enforce the real FK.
    private sealed class InvalidJobTaskForeignKeyInterceptor(Guid missingJobId) : SaveChangesInterceptor
    {
        public Exception? Failure { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            var task = eventData.Context!.ChangeTracker.Entries<JobTask>()
                .SingleOrDefault(entry => entry.State == EntityState.Added);
            if (task is not null)
            {
                task.Property(t => t.JobId).CurrentValue = missingJobId;
            }
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        public override Task SaveChangesFailedAsync(
            DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
        {
            Failure = eventData.Exception;
            return base.SaveChangesFailedAsync(eventData, cancellationToken);
        }
    }

    private sealed class ThrowingSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            // Fail the business write, not creation of the authenticated test account.
            if (eventData.Context!.ChangeTracker.Entries<Job>()
                .Any(entry => entry.State == EntityState.Added))
            {
                throw new InvalidOperationException(SensitiveMarker);
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class ThrowingCommandInterceptor(Exception exception) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            // Identity must be able to query AspNetUsers before the business endpoint runs.
            if (command.CommandText.Contains("\"Jobs\"", StringComparison.Ordinal))
            {
                throw exception;
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
