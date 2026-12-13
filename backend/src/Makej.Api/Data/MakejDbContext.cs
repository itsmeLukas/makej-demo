using Makej.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Data;

public class MakejDbContext(DbContextOptions<MakejDbContext> options) : DbContext(options)
{
    public DbSet<Job> Jobs => Set<Job>();
    public DbSet<JobTask> JobTasks => Set<JobTask>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Entity configuration
        modelBuilder.Entity<Job>()
            .HasMany(job => job.JobTasks)
            .WithOne()
            .HasForeignKey(task => task.JobId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Job>()
            .Property(job => job.Name)
            .IsRequired()
            .HasMaxLength(100);

        modelBuilder.Entity<Job>()
            .Property(job => job.Description)
            .HasMaxLength(1000);

        modelBuilder.Entity<JobTask>()
            .Property(jobTask => jobTask.Name)
            .IsRequired()
            .HasMaxLength(200);

        modelBuilder.Entity<Job>()
            .Navigation(job => job.JobTasks)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}