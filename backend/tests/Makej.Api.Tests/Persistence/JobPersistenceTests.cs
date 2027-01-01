using Makej.Api.Models;
using Makej.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Makej.Api.Tests.Persistence;

public class JobPersistenceTests : IClassFixture<PostgreSqlFixture>
{
    private readonly PostgreSqlFixture _fixture;

    public JobPersistenceTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task SaveJob_WhenValid_PersistsJobInDatabase()
    {
        //Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Test job");

        //Act
        dbContext.Jobs.Add(job);
        await dbContext.SaveChangesAsync();
        //Assert
        await using var newDbContext = _fixture.CreateDbContext();
        var jobTest = await newDbContext.Jobs.FindAsync(job.Id);
        Assert.NotNull(jobTest);
        Assert.Equal(job.Id, jobTest.Id);
        Assert.Equal(job.Name, jobTest.Name);
        Assert.Equal(job.Status, jobTest.Status);
    }

    [Fact]
    public async Task SaveJobTask_WhenValid_PersistsRelationship()
    {
        //Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("Test job");
        var jobTask = new JobTask(job.Id, "Test task", new DateOnly(2026, 1, 1));

        //Act
        dbContext.Jobs.Add(job);
        dbContext.JobTasks.Add(jobTask);
        await dbContext.SaveChangesAsync();
        //Assert
        await using var newDbContext = _fixture.CreateDbContext();
        var persistedJobTask = await newDbContext.JobTasks.FindAsync(jobTask.Id);
        Assert.NotNull(persistedJobTask);
        Assert.Equal(jobTask.Id, persistedJobTask.Id);
        Assert.Equal(jobTask.Name, persistedJobTask.Name);
        Assert.Equal(jobTask.Status, persistedJobTask.Status);
        Assert.Equal(jobTask.DueDate, persistedJobTask.DueDate);
        Assert.Equal(job.Id, persistedJobTask.JobId);
    }

    [Fact]
    public async Task GetJob_WhenIncludingJobTasks_ReturnsRelatedTasks()
    {
        //Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job1 = new Job("Test job1");
        var jobTask1 = new JobTask(job1.Id, "Test task1", new DateOnly(2026, 1, 1));
        var jobTask2 = new JobTask(job1.Id, "Test task2", new DateOnly(2025, 1, 1));
        var jobTask3 = new JobTask(job1.Id, "Test task3", new DateOnly(2024, 1, 1));

        var job2 = new Job("Test job2");
        var job2Task1 = new JobTask(job2.Id, "Test task21", new DateOnly(2023, 1, 1));

        //Act
        dbContext.Jobs.AddRange(job1, job2);

        dbContext.JobTasks.AddRange(
            jobTask1, jobTask2, jobTask3, job2Task1);

        await dbContext.SaveChangesAsync();

        await using var newDbContext = _fixture.CreateDbContext();
        var persistedJob = await newDbContext.Jobs
            .Include(job => job.JobTasks)
            .SingleAsync(job => job.Id == job1.Id);

        //Assert
        Assert.Equal(3, persistedJob.JobTasks.Count);
        Assert.All(persistedJob.JobTasks, task =>
            {
                Assert.Equal(job1.Id, task.JobId);
            }
        );
        Assert.Contains(persistedJob.JobTasks,
            task => task.Id == jobTask1.Id);

        Assert.Contains(persistedJob.JobTasks,
            task => task.Id == jobTask2.Id);

        Assert.Contains(persistedJob.JobTasks,
            task => task.Id == jobTask3.Id);
    }

    [Fact]
    public async Task SaveJobTask_WhenJobDoesNotExist_ThrowsException()
    {
        // Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var jobTask = new JobTask(Guid.NewGuid(), "Orphan Task", new DateOnly(2026, 1, 1));
        dbContext.JobTasks.Add(jobTask);
        // Act & Assert
        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync()
        );
        var postgresException = Assert.IsType<PostgresException>(exception.InnerException);

        Assert.Equal(
            PostgresErrorCodes.ForeignKeyViolation,
            postgresException.SqlState);
    }

    [Fact]
    public async Task DeleteJob_WhenJobHasTasks_ThrowsForeignKeyViolation()
    {
        // Arrange
        await using var dbContext = _fixture.CreateDbContext();
        var job = new Job("job");
        var jobTask = new JobTask(job.Id, "jobTask");
        dbContext.Jobs.Add(job);
        dbContext.JobTasks.Add(jobTask);
        await dbContext.SaveChangesAsync();
        // Act & Assert
        await using var newDbContext = _fixture.CreateDbContext();
        var persistedJob = await newDbContext.Jobs.FindAsync(job.Id);

        Assert.NotNull(persistedJob);
        newDbContext.Jobs.Remove(persistedJob);
        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => newDbContext.SaveChangesAsync());

        var postgresException = Assert.IsType<PostgresException>(exception.InnerException);

        Assert.Equal(
            PostgresErrorCodes.ForeignKeyViolation,
            postgresException.SqlState);
    }

    [Fact]
    public async Task DeleteCrewMember_WhenAssignedToTask_ThrowsForeignKeyViolation()
    {
        await using var db = _fixture.CreateDbContext();
        var job = new Job("Assigned job");
        var member = new CrewMember("Petr Novák");
        var task = new JobTask(job.Id, "Assigned task", assigneeId: member.Id);
        db.Jobs.Add(job);
        db.CrewMembers.Add(member);
        db.JobTasks.Add(task);
        await db.SaveChangesAsync();

        await using var deletion = _fixture.CreateDbContext();
        var persistedMember = await deletion.CrewMembers.SingleAsync(c => c.Id == member.Id);
        deletion.CrewMembers.Remove(persistedMember);
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => deletion.SaveChangesAsync());
        var postgres = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, postgres.SqlState);
    }
}
