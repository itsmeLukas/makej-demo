using Makej.Api.Models;
using Makej.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Makej.Api.Tests.Data;

// A dedicated xUnit class fixture owns this database: never downgrade another test's database.
public class EntityAuditingMigrationTests : IClassFixture<PostgreSqlFixture>
{
    private readonly PostgreSqlFixture _fixture;

    public EntityAuditingMigrationTests(PostgreSqlFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Migrate_WithExistingRows_BackfillsTimestampsAndPreservesData()
    {
        // Arrange: recreate the schema before the auditing migration on the isolated container.
        var jobId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        var jobCreated = new DateTime(2026, 11, 28, 8, 30, 0, DateTimeKind.Utc);
        var taskCreated = jobCreated.AddDays(1);
        var dueDate = new DateOnly(2026, 12, 20);

        await using (var db = _fixture.CreateDbContext())
        {
            var migrations = db.Database.GetMigrations().ToArray();
            var auditing = migrations.Single(m => m.EndsWith("_AddEntityAuditing", StringComparison.Ordinal));
            var previous = migrations[Array.IndexOf(migrations, auditing) - 1];
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(previous);

            // Use parameterized SQL: the current EF model expects UpdatedAt,
            // which deliberately does not exist in the old schema.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "Jobs" ("Id", "Name", "Description", "Status", "CreatedAt")
                VALUES ({jobId}, {"Legacy job"}, {"Legacy description"}, {(int)JobStatus.Active}, {jobCreated});
                """);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "JobTasks" ("Id", "JobId", "Name", "DueDate", "Status", "CreatedAt")
                VALUES ({taskId}, {jobId}, {"Legacy task"}, {dueDate}, {(int)JobTaskStatus.Completed}, {taskCreated});
                """);

            // Act
            await db.Database.MigrateAsync();
            Assert.Contains(auditing, await db.Database.GetAppliedMigrationsAsync());
        }

        // Assert: query with the current model in a new context.
        await using var verification = _fixture.CreateDbContext();
        var job = await verification.Jobs.AsNoTracking().SingleAsync(j => j.Id == jobId);
        var task = await verification.JobTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);

        Assert.Equal("Legacy job", job.Name);
        Assert.Equal("Legacy description", job.Description);
        Assert.Equal(JobStatus.Active, job.Status);
        Assert.Equal(jobCreated, job.CreatedAt);
        Assert.Equal(jobCreated, job.UpdatedAt);
        Assert.Equal(DateTimeKind.Utc, job.UpdatedAt.Kind);

        Assert.Equal(jobId, task.JobId);
        Assert.Equal("Legacy task", task.Name);
        Assert.Equal(dueDate, task.DueDate);
        Assert.Equal(JobTaskStatus.Completed, task.Status);
        Assert.Equal(taskCreated, task.CreatedAt);
        Assert.Equal(taskCreated, task.UpdatedAt);
        Assert.Null(task.AssigneeId);
        Assert.Equal(DateTimeKind.Utc, task.UpdatedAt.Kind);
    }
}
