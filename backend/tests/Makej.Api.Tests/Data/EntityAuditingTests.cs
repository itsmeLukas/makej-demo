using System.Net;
using System.Net.Http.Json;
using Makej.Api.Features.Jobs.CreateJob;
using Makej.Api.Features.JobTasks.CreateJobTask;
using Makej.Api.Models;
using Makej.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Tests.Data;

public class EntityAuditingTests : IClassFixture<PostgreSqlFixture>, IAsyncLifetime
{
    private readonly PostgreSqlFixture _fixture;
    private readonly ControlledTimeProvider _clock = new();
    private readonly MakejWebApplicationFactory _factory;
    private HttpClient _client = null!;

    public EntityAuditingTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
        _factory = new MakejWebApplicationFactory(fixture.ConnectionString, _clock);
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
    public async Task CreateEntities_WithValidRequests_InitializesBothTimestampsAndPreservesParent()
    {
        // Act: exercise the application's interceptor registration, not just the fixture.
        using var jobResponse = await _client.PostAsJsonAsync("/api/jobs",
            new { name = "Audit create", description = "Original" });
        Assert.Equal(HttpStatusCode.Created, jobResponse.StatusCode);
        var createdJob = await jobResponse.Content.ReadFromJsonAsync<CreateJobResponse>(TestApiJson.Options);
        Assert.NotNull(createdJob);
        var job = await ReadJobAsync(createdJob.Id);
        AssertInitialized(job.CreatedAt, job.UpdatedAt);

        _clock.Advance();
        using var taskResponse = await _client.PostAsJsonAsync($"/api/jobs/{job.Id}/tasks",
            new { name = "Audit task", dueDate = "2026-12-20" });
        Assert.Equal(HttpStatusCode.Created, taskResponse.StatusCode);
        var createdTask = await taskResponse.Content.ReadFromJsonAsync<CreateJobTaskResponse>(TestApiJson.Options);
        Assert.NotNull(createdTask);

        // Assert
        var task = await ReadTaskAsync(createdTask.Id);
        AssertInitialized(task.CreatedAt, task.UpdatedAt);
        Assert.Equal(job.Id, task.JobId);
        var parent = await ReadJobAsync(job.Id);
        Assert.Equal(job.CreatedAt, parent.CreatedAt);
        Assert.Equal(job.UpdatedAt, parent.UpdatedAt);
    }

    [Fact]
    public async Task UpdateJob_WithChangeRetryAndInvalidRequest_UpdatesTimestampOnlyOnRealChange()
    {
        // Arrange
        var (job, _) = await SeedAsync();
        var uri = $"/api/jobs/{job.Id}";
        var request = new { name = "Changed name", description = "Changed description" };

        // Act and assert: both fields change.
        _clock.Advance();
        using var response = await _client.PutAsJsonAsync(uri, request);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var changed = await ReadJobAsync(job.Id);
        Assert.Equal(request.name, changed.Name);
        Assert.Equal(request.description, changed.Description);
        Assert.Equal(job.CreatedAt, changed.CreatedAt);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, changed.UpdatedAt);
        Assert.True(changed.UpdatedAt > job.UpdatedAt);

        // The retry must not update the timestamp even when time advances.
        _clock.Advance();
        using var retry = await _client.PutAsJsonAsync(uri, request);
        Assert.Equal(HttpStatusCode.NoContent, retry.StatusCode);
        Assert.Equal(changed.UpdatedAt, (await ReadJobAsync(job.Id)).UpdatedAt);

        _clock.Advance();
        using var invalid = await _client.PutAsJsonAsync(uri,
            new { name = "", description = "Invalid" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var final = await ReadJobAsync(job.Id);
        Assert.Equal(changed.Name, final.Name);
        Assert.Equal(changed.Description, final.Description);
        Assert.Equal(job.CreatedAt, final.CreatedAt);
        Assert.Equal(changed.UpdatedAt, final.UpdatedAt);
    }

    [Fact]
    public async Task UpdateJobTask_WithChangeAndRepeatedCompletion_UpdatesOnlyTaskOnRealChange()
    {
        // Arrange
        var (job, task) = await SeedAsync();
        var uri = $"/api/jobs/{job.Id}/tasks/{task.Id}";
        var request = new { name = "Changed task", dueDate = "2026-12-21" };

        // Act and assert: edit, retry, complete, retry.
        _clock.Advance();
        using var update = await _client.PutAsJsonAsync(uri, request);
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);
        var changed = await ReadTaskAsync(task.Id);
        Assert.Equal(request.name, changed.Name);
        Assert.Equal(new DateOnly(2026, 12, 21), changed.DueDate);
        Assert.Equal(task.CreatedAt, changed.CreatedAt);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, changed.UpdatedAt);
        Assert.True(changed.UpdatedAt > task.UpdatedAt);
        Assert.Equal(job.UpdatedAt, (await ReadJobAsync(job.Id)).UpdatedAt);

        _clock.Advance();
        using var retry = await _client.PutAsJsonAsync(uri, request);
        Assert.Equal(HttpStatusCode.NoContent, retry.StatusCode);
        Assert.Equal(changed.UpdatedAt, (await ReadTaskAsync(task.Id)).UpdatedAt);

        _clock.Advance();
        using var complete = await _client.PutAsync(uri + "/complete", null);
        Assert.Equal(HttpStatusCode.NoContent, complete.StatusCode);
        var completed = await ReadTaskAsync(task.Id);
        Assert.Equal(JobTaskStatus.Completed, completed.Status);
        Assert.Equal(task.CreatedAt, completed.CreatedAt);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, completed.UpdatedAt);

        _clock.Advance();
        using var completeRetry = await _client.PutAsync(uri + "/complete", null);
        Assert.Equal(HttpStatusCode.NoContent, completeRetry.StatusCode);
        var final = await ReadTaskAsync(task.Id);
        Assert.Equal(JobTaskStatus.Completed, final.Status);
        Assert.Equal(task.CreatedAt, final.CreatedAt);
        Assert.Equal(completed.UpdatedAt, final.UpdatedAt);
        var parent = await ReadJobAsync(job.Id);
        Assert.Equal(job.CreatedAt, parent.CreatedAt);
        Assert.Equal(job.UpdatedAt, parent.UpdatedAt);
    }

    [Fact]
    public async Task UpdateJob_WithClientSuppliedTimestamps_IgnoresAuditFields()
    {
        // Arrange
        var (job, _) = await SeedAsync();
        var uri = $"/api/jobs/{job.Id}";
        var forged = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        // Act: actual business change, with forged audit values.
        _clock.Advance();
        using var response = await _client.PutAsJsonAsync(uri, new
        {
            name = "Server controlled audit",
            description = job.Description,
            createdAt = forged,
            updatedAt = forged
        });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        // Assert
        var changed = await ReadJobAsync(job.Id);
        Assert.Equal("Server controlled audit", changed.Name);
        Assert.Equal(job.CreatedAt, changed.CreatedAt);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, changed.UpdatedAt);

        _clock.Advance();
        using var retry = await _client.PutAsJsonAsync(uri, new
        {
            name = changed.Name,
            description = changed.Description,
            createdAt = forged,
            updatedAt = forged
        });
        Assert.Equal(HttpStatusCode.NoContent, retry.StatusCode);
        var final = await ReadJobAsync(job.Id);
        Assert.Equal(job.CreatedAt, final.CreatedAt);
        Assert.Equal(changed.UpdatedAt, final.UpdatedAt);
    }

    [Fact]
    public async Task SaveChanges_WithTrackedEntities_AuditsSynchronouslyAndUsesOneTimestamp()
    {
        // Arrange
        await using var db = _fixture.CreateDbContext(_clock);
        var job = new Job("Sync job");
        var task = new JobTask(job.Id, "Sync task");
        db.Jobs.Add(job);
        db.JobTasks.Add(task);

        // Act: synchronous insert.
        db.SaveChanges();
        var originalJob = await ReadJobAsync(job.Id);
        var originalTask = await ReadTaskAsync(task.Id);
        AssertInitialized(originalJob.CreatedAt, originalJob.UpdatedAt);
        AssertInitialized(originalTask.CreatedAt, originalTask.UpdatedAt);

        // Act: both tracked entities change in a single save.
        _clock.Advance();
        job.UpdateDetails("Sync updated job", null);
        task.UpdateDetails("Sync updated task", null, null);
        db.SaveChanges();

        // Assert
        var changedJob = await ReadJobAsync(job.Id);
        var changedTask = await ReadTaskAsync(task.Id);
        Assert.Equal(originalJob.CreatedAt, changedJob.CreatedAt);
        Assert.Equal(originalTask.CreatedAt, changedTask.CreatedAt);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, changedJob.UpdatedAt);
        Assert.Equal(changedJob.UpdatedAt, changedTask.UpdatedAt);

        _clock.Advance();
        Assert.Equal(0, db.SaveChanges());
        Assert.Equal(changedJob.UpdatedAt, (await ReadJobAsync(job.Id)).UpdatedAt);
        Assert.Equal(changedTask.UpdatedAt, (await ReadTaskAsync(task.Id)).UpdatedAt);
    }

    [Fact]
    public async Task SaveChangesAsync_WhenForeignKeyViolationOccurs_RollsBackAuditAndRetryUsesNewTime()
    {
        // Arrange: existing tracked job and an invalid dependent in one save.
        var (original, _) = await SeedAsync();
        await using var db = _fixture.CreateDbContext(_clock);
        var job = await db.Jobs.SingleAsync(j => j.Id == original.Id);
        var invalidTask = new JobTask(Guid.NewGuid(), "Missing parent");
        db.JobTasks.Add(invalidTask);
        job.UpdateDetails("Changed after failure", original.Description);
        _clock.Advance();
        var failedAttemptTime = _clock.GetUtcNow().UtcDateTime;

        // Act: a real PostgreSQL foreign key violation, after auditing runs.
        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => db.SaveChangesAsync());
        var postgres = Assert.IsType<Npgsql.PostgresException>(exception.InnerException);
        Assert.Equal(Npgsql.PostgresErrorCodes.ForeignKeyViolation, postgres.SqlState);

        // Assert: the interceptor changed the tracked object, not persisted data.
        Assert.Equal(failedAttemptTime, job.UpdatedAt);
        var afterFailure = await ReadJobAsync(job.Id);
        Assert.Equal(original.Name, afterFailure.Name);
        Assert.Equal(original.Description, afterFailure.Description);
        Assert.Equal(original.CreatedAt, afterFailure.CreatedAt);
        Assert.Equal(original.UpdatedAt, afterFailure.UpdatedAt);
        await using (var verification = _fixture.CreateDbContext())
        {
            Assert.False(await verification.JobTasks.AnyAsync(t => t.Id == invalidTask.Id));
        }

        // Repair the pending changes and retry with a later controlled time.
        db.Entry(invalidTask).State = EntityState.Detached;
        _clock.Advance();
        await db.SaveChangesAsync();

        var afterRetry = await ReadJobAsync(job.Id);
        Assert.Equal("Changed after failure", afterRetry.Name);
        Assert.Equal(original.CreatedAt, afterRetry.CreatedAt);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, afterRetry.UpdatedAt);
        Assert.True(afterRetry.UpdatedAt > failedAttemptTime);
        await using var finalVerification = _fixture.CreateDbContext();
        Assert.False(await finalVerification.JobTasks.AnyAsync(t => t.Id == invalidTask.Id));
    }

    private async Task<(Job Job, JobTask Task)> SeedAsync()
    {
        await using var db = _fixture.CreateDbContext(_clock);
        var job = new Job("Original job", "Original description");
        var task = new JobTask(job.Id, "Original task");
        db.Jobs.Add(job);
        db.JobTasks.Add(task);
        await db.SaveChangesAsync();
        var persistedJob = await ReadJobAsync(job.Id);
        var persistedTask = await ReadTaskAsync(task.Id);
        return (persistedJob, persistedTask);
    }

    private async Task<Job> ReadJobAsync(Guid id)
    {
        await using var db = _fixture.CreateDbContext();
        return await db.Jobs.AsNoTracking().SingleAsync(j => j.Id == id);
    }

    private async Task<JobTask> ReadTaskAsync(Guid id)
    {
        await using var db = _fixture.CreateDbContext();
        return await db.JobTasks.AsNoTracking().SingleAsync(t => t.Id == id);
    }

    private static void AssertInitialized(DateTime createdAt, DateTime updatedAt)
    {
        Assert.NotEqual(default, createdAt);
        Assert.Equal(DateTimeKind.Utc, createdAt.Kind);
        Assert.Equal(DateTimeKind.Utc, updatedAt.Kind);
        Assert.Equal(createdAt, updatedAt);
    }

    // Test-local clock; no extra NuGet dependency or wall-clock sleeps.
    private sealed class ControlledTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow = new(2040, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance() => _utcNow = _utcNow.AddHours(1);
    }
}
